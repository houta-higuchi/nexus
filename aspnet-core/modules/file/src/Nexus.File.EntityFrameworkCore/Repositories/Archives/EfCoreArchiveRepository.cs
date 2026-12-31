using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.File.Archives;
using Nexus.File.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Archives;

public sealed class EfCoreArchiveRepository : IArchiveRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreArchiveRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task FinishDeletionAsync(Guid ruleId, long revision, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.ArchiveRules.Where(r => r.Id == ruleId && r.Deleting && r.Revision == revision)
            .ExecuteDeleteAsync(ct);
    }

    public async Task<ArchivePlan[]> ReadAsync(FileTask task, ArchiveProgress? progress, int size, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var query = db.ArchiveRules.Where(r => r.IsEnabled || r.Deleting);
        query = progress == null ? query.Where(r => !r.Deleting)
            : query.Where(r => r.Id == task.TargetId && r.Revision == progress.Revision);
        var rules = await query.AsSingleQuery().OrderBy(r => r.Id).Select(r => new
        {
            r.Id, r.Revision, r.Deleting,
            Items = db.ArchiveRuleItems.Where(i => i.RuleId == r.Id).OrderBy(i => i.SortOrder)
                .Select(i => i.TagId).ToArray()
        }).ToArrayAsync(ct);
        if (rules.Length == 0) return [];
        var rule = rules[0];
        var after = rule.Deleting ? Guid.Empty : progress?.Cursor ?? Guid.Empty;
        while (true)
        {
            var ids = progress == null ? [task.TargetId] : await CandidatesAsync(db, task.TargetId,
                rule.Deleting ? null : rule.Items[0], after, size, ct);
            if (ids.Length == 0) return [];

            // 一次投影同一快照下的修订号和标签。普通名称改变时由规则修订号保护。
            var filter = rules.SelectMany(r => r.Items).Distinct().ToArray();
            var files = await db.Files.AsSingleQuery().Where(f => ids.Contains(f.Id)).OrderBy(f => f.Id).Select(f => new
            {
                f.Id, f.TagRevision,
                Tags = (from t in db.FileTags
                        join tag in db.Tags on t.TagId equals tag.Id
                        join v in db.TagValues on t.TagValueId equals v.Id into children
                        from value in children.DefaultIfEmpty()
                        where t.FileId == f.Id && ids.Contains(t.FileId) && filter.Contains(t.TagId)
                        orderby t.TagId, t.TagValueId
                        select new { t.TagId, Segment = t.TagValueId == null ? tag.Name : value.Value }).ToArray()
            }).ToArrayAsync(ct);
            var plans = new List<ArchivePlan>();
            foreach (var file in files)
            {
                var tags = file.Tags.GroupBy(t => t.TagId).ToDictionary(g => g.Key, g => g.Select(t => t.Segment).ToArray());
                foreach (var active in rules)
                    plans.Add(new ArchivePlan(file.Id, file.TagRevision, active.Id, active.Revision,
                        ArchiveMatch.Compute(active.Deleting ? [] : active.Items, tags)));
            }
            if (plans.Count > 0 || progress == null) return plans.ToArray();
            // 候选取出后整页进入回收站时，继续从最后一个候选向后读。
            after = ids[^1];
        }
    }

    // 各分支分别限制数量，再合并去重。旧来源、已报异常即使不再满足首标签也能被处理。
    private static Task<Guid[]> CandidatesAsync(FileDbContext db, Guid rule, Guid? tag, Guid after, int size,
        CancellationToken ct) => db.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT "FileId" AS "Value" FROM (
                (SELECT DISTINCT "FileId" FROM "FileTags"
                 WHERE "TagId" = {tag}::uuid AND "FileId" > {after}
                    AND ("TagValueId" IS NULL OR EXISTS (
                        SELECT FROM "TagValues" v WHERE v."Id" = "FileTags"."TagValueId" AND v."ScopeId" IS NULL))
                    AND EXISTS (SELECT FROM "Files" WHERE "Id" = "FileTags"."FileId" AND NOT "IsDeleted")
                 ORDER BY "FileId" LIMIT {size})
                UNION ALL
                (SELECT DISTINCT "FileId" FROM "FileDirectorySources"
                 WHERE "RuleId" = {rule} AND "FileId" > {after} ORDER BY "FileId" LIMIT {size})
                UNION ALL
                (SELECT "FileId" FROM "ArchiveExceptions"
                 WHERE "RuleId" = {rule} AND "FileId" > {after} ORDER BY "FileId" LIMIT {size})
            ) candidates ORDER BY "FileId" LIMIT {size}
            """).ToArrayAsync(ct);

    public async Task ApplyAsync(FileTask task, ArchivePlan[] plans, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (db.Database.CurrentTransaction != null) throw new InvalidOperationException("归档按文件独立提交。");
        var data = JsonSerializer.Serialize(plans.GroupBy(p => p.FileId).Select(g => g.ToArray()));
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"CALL file_archive_batch({task.Id}, {task.LeaseId}, {data}::jsonb)", ct);
    }
}
