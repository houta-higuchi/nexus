using Microsoft.EntityFrameworkCore;
using Nexus.File.Errors;
using Nexus.File.Files;
using Nexus.File.Tags;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Tags;

public sealed class EfCoreTagRepository : ITagRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreTagRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task RequireAvailableAsync(Tag tag, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(7108, hashtext({tag.NormalizedName}))", ct);
        if (await db.Tags.AnyAsync(t => t.NormalizedName == tag.NormalizedName && t.Id != tag.Id, ct))
            throw new BusinessException(TagErrorCodes.Duplicate);
    }

    public async Task<Tag> LockAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Tags.FromSqlInterpolated($"""SELECT * FROM "Tags" WHERE "Id" = {id} FOR UPDATE""")
            .SingleOrDefaultAsync(ct) ?? throw new BusinessException(TagErrorCodes.Missing);
    }

    public async Task<Tag[]> LockNamesAsync(string[] names, CancellationToken ct)
    {
        // 管理操作在同一一级标签上取排他锁，保护名称、状态及子标签直至发布提交。
        var db = await _databases.GetDbContextAsync();
        return await db.Tags.FromSqlInterpolated($"""
            SELECT * FROM "Tags" WHERE "NormalizedName" = ANY({names}) ORDER BY "Id" FOR SHARE
            """).ToArrayAsync(ct);
    }

    public async Task<TagValue[]> ResolveValuesAsync(TagValue[] candidates, bool create, CancellationToken ct)
    {
        if (candidates.Length == 0) return [];
        var db = await _databases.GetDbContextAsync();
        candidates = candidates.DistinctBy(v => v.Identity()).ToArray();
        var scopes = candidates.Select(v => v.ScopeId).ToArray();
        var parents = candidates.Select(v => v.TagId).ToArray();
        var values = candidates.Select(v => v.Value).ToArray();
        if (create)
        {
            // 按固定顺序写入，避免交错请求在唯一索引上相互等待。另起查询读取竞争方提交的 ID。
            var ids = candidates.Select(v => v.Id).ToArray();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "TagValues" ("Id", "TagId", "ScopeId", "Value", "Type", "IsEnabled")
                SELECT id, parent, scope, val, 'Category', true
                FROM unnest({ids}, {parents}, {scopes}, {values}) x(id, parent, scope, val)
                ORDER BY parent, scope, val COLLATE "C" ON CONFLICT ("TagId", "ScopeId", "Value") DO NOTHING
                """, ct);
        }
        return await db.TagValues.FromSqlInterpolated($"""
            SELECT v.* FROM "TagValues" v JOIN unnest({parents}, {scopes}, {values}) x(parent, scope, val)
            ON v."TagId" = parent AND v."ScopeId" IS NOT DISTINCT FROM scope AND v."Value" = val
            """).ToArrayAsync(ct);
    }

    // 每次只传入当前分类已获准的范围与文件配对。不能把两列分别当作白名单。
    public async Task<(long Total, (Guid ScopeId, Guid FileId)[] Hits)> ScanAsync(
        Guid categoryId, string value, Guid? scopeId, (Guid ScopeId, Guid FileId)[] permitted,
        int offset, int size, CancellationToken ct)
    {
        if (offset < 0 || size is < 1 or > 100 || scopeId == Guid.Empty || string.IsNullOrEmpty(value))
            throw new BusinessException(TagErrorCodes.Invalid);
        var allowed = permitted.Where(p => scopeId == null || p.ScopeId == scopeId).Distinct().ToArray();
        if (allowed.Length == 0) return (0, []);
        var db = await _databases.GetDbContextAsync();
        var scopes = allowed.Select(p => p.ScopeId).ToArray();
        var files = allowed.Select(p => p.FileId).ToArray();
        var links = db.FileTags.FromSqlInterpolated($"""
            SELECT t.* FROM unnest({scopes}, {files}) a(scope, file)
            JOIN "TagValues" v ON v."ScopeId" = a.scope AND v."TagId" = {categoryId} AND v."Value" = {value}
            JOIN "FileTags" t ON t."TagValueId" = v."Id" AND t."FileId" = a.file
            """).IgnoreQueryFilters(["UnscopedLinks"]);
        var hits = from link in links
                   join file in db.Files on link.FileId equals file.Id
                   join child in db.TagValues on link.TagValueId equals child.Id
                   select new { ScopeId = child.ScopeId!.Value, link.FileId };
        var total = await hits.LongCountAsync(ct);
        var page = await hits.OrderBy(h => h.ScopeId).ThenBy(h => h.FileId).Skip(offset).Take(size).ToArrayAsync(ct);
        return (total, page.Select(h => (h.ScopeId, h.FileId)).ToArray());
    }

    public async Task<StoredFile> LockFileAsync(Guid fileId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {fileId} FOR UPDATE""")
            .SingleOrDefaultAsync(ct) ?? throw new BusinessException(UploadErrorCodes.FileMissing);
    }

    public async Task<Guid[]?> TransferAsync(Guid source, Guid target, int size, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 源标签禁止新增。先按 ID 锁定一页文件，再用新快照读取并发编辑后的实际关联。
        var files = await db.Files.FromSqlInterpolated($"""
            SELECT f.* FROM "FileTags" t JOIN "Files" f ON t."FileId" = f."Id"
            WHERE t."TagId" = {source} AND t."Type" = 'Normal' ORDER BY f."Id" LIMIT {size} FOR UPDATE OF f
            """).IgnoreQueryFilters().ToArrayAsync(ct);
        var ids = files.Select(f => f.Id).ToArray();
        if (ids.Length == 0) return null;
        var changed = await db.Database.SqlQuery<Guid>($"""
            DELETE FROM "FileTags" WHERE "FileId" = ANY({ids}) AND "TagId" = {source} AND "Type" = 'Normal'
            RETURNING "FileId" AS "Value"
            """).ToArrayAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FileTags" ("Id", "FileId", "TagId", "Type")
            SELECT gen_random_uuid(), id, {target}, 'Normal' FROM unnest({changed}) id
            ON CONFLICT ("FileId", "TagId", "TagValueId") DO NOTHING
            """, ct);
        var affected = changed.ToHashSet();
        foreach (var file in files.Where(f => affected.Contains(f.Id))) file.ChangeTags();
        return changed;
    }
}
