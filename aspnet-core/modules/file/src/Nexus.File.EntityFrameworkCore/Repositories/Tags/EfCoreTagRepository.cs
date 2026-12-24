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
        var parents = candidates.Select(v => v.TagId).ToArray();
        var values = candidates.Select(v => v.Value).ToArray();
        if (create)
        {
            // 按固定顺序写入，避免交错请求在唯一索引上相互等待。另起查询读取竞争方提交的 ID。
            var ids = candidates.Select(v => v.Id).ToArray();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT INTO "TagValues" ("Id", "TagId", "Value", "Type", "IsEnabled")
                SELECT id, parent, val, 'Category', true FROM unnest({ids}, {parents}, {values}) x(id, parent, val)
                ORDER BY parent, val COLLATE "C" ON CONFLICT ("TagId", "Value") DO NOTHING
                """, ct);
        }
        return await db.TagValues.FromSqlInterpolated($"""
            SELECT v.* FROM "TagValues" v JOIN unnest({parents}, {values}) x(parent, val)
            ON v."TagId" = parent AND v."Value" = val
            """).ToArrayAsync(ct);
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
            WHERE t."TagId" = {source} ORDER BY f."Id" LIMIT {size} FOR UPDATE OF f
            """).IgnoreQueryFilters().ToArrayAsync(ct);
        var ids = files.Select(f => f.Id).ToArray();
        if (ids.Length == 0) return null;
        var changed = await db.Database.SqlQuery<Guid>($"""
            DELETE FROM "FileTags" WHERE "FileId" = ANY({ids}) AND "TagId" = {source} RETURNING "FileId" AS "Value"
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
