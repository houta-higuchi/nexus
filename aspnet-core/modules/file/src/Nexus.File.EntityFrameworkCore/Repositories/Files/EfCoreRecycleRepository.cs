using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Nexus.File.Files;
using Nexus.File.Tasks;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreRecycleRepository : IRecycleRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;
    private readonly IGuidGenerator _ids;
    private readonly IConfiguration _settings;

    public EfCoreRecycleRepository(IDbContextProvider<FileDbContext> databases, IGuidGenerator ids, IConfiguration settings)
    {
        _settings = settings;
        _databases = databases;
        _ids = ids;
    }

    public async Task<IQueryable<StoredFile>> DeletedAsync() =>
        (await _databases.GetDbContextAsync()).Files.IgnoreQueryFilters().Where(f => f.IsDeleted).AsNoTracking();

    public async Task DeleteAsync(Guid id, Guid? actor, DateTime now, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 先锁文件，后用新快照读取手动来源，避免等待期间漏掉刚刚提交的关联。
        if (!await db.Files.FromSqlInterpolated($"""SELECT * FROM "Files" WHERE "Id" = {id} FOR UPDATE""").AnyAsync(ct))
            throw new BusinessException(UploadErrorCodes.FileMissing);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Files" SET "IsDeleted" = true, "DeletionTime" = {now}, "DeleterId" = {actor},
                "ConcurrencyStamp" = gen_random_uuid()::text,
                "ManualDirectories" = ARRAY(SELECT d."DirectoryId" FROM "FileDirectories" d
                    JOIN "FileDirectorySources" s ON s."FileDirectoryId" = d."Id"
                    WHERE d."FileId" = {id} AND s."RuleId" IS NULL)
            WHERE "Id" = {id};
            DELETE FROM "FileDirectories" WHERE "FileId" = {id};
            DELETE FROM "ArchiveExceptions" WHERE "FileId" = {id};
            """, ct);
    }

    public async Task RestoreAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 共享树锁与删除、移动互斥。快照及祖先检查全部留在数据库中。
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock_shared(7107, 1)", ct);
        if (await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "Files" SET "IsDeleted" = false, "DeletionTime" = NULL, "DeleterId" = NULL,
                "ConcurrencyStamp" = gen_random_uuid()::text
            WHERE "Id" = {id} AND "IsDeleted"
            """, ct) == 0) throw new BusinessException(UploadErrorCodes.FileMissing);

        await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH RECURSIVE paths(target, node, parent) AS (
                SELECT d."Id", d."Id", d."ParentId" FROM "Files" f
                JOIN "Directories" d ON d."Id" = ANY(f."ManualDirectories")
                WHERE f."Id" = {id}
                UNION ALL
                SELECT p.target, d."Id", d."ParentId" FROM paths p JOIN "Directories" d ON d."Id" = p.parent
            ), links AS (
                INSERT INTO "FileDirectories" ("Id", "FileId", "DirectoryId")
                SELECT gen_random_uuid(), {id}, target FROM paths WHERE target = node
                AND target NOT IN (
                    SELECT p.target FROM paths p JOIN "FileTasks" t ON t."FileId" = p.node
                    WHERE t."Type" = 'BatchFiles' AND t."Progress" LIKE 'DeleteDirectory%'
                    AND t."Status" IN ('Pending','Running','Paused','Failed')
                )
                RETURNING "Id"
            )
            INSERT INTO "FileDirectorySources" ("Id", "FileDirectoryId", "SourceType", "FileId")
            SELECT gen_random_uuid(), "Id", 'Manual', {id} FROM links;
            UPDATE "Files" SET "ManualDirectories" = NULL WHERE "Id" = {id};
            """, ct);
        db.FileTasks.Add(new FileTask(_ids.Create(), id));
    }

    public async Task<bool> RetiredAsync(string tenant, Guid fileId, Guid versionId, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (
                SELECT FROM retired_file_version
                WHERE tenant={tenant} AND file_id={fileId} AND version_id={versionId}
                    AND NOT EXISTS (SELECT FROM "Files" WHERE "Id"={fileId})
                    AND NOT EXISTS (SELECT FROM "FileVersions" WHERE "Id"={versionId})
            ) AS "Value"
            """).SingleAsync(ct);
    }

    public async Task PurgeAsync(Guid id, DateTime? cutoff, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (!await db.Files.FromSqlInterpolated($"""
            SELECT * FROM "Files" WHERE "Id" = {id} AND "IsDeleted"
                AND ({cutoff}::timestamptz IS NULL OR "DeletionTime" <= {cutoff}) FOR UPDATE
            """).IgnoreQueryFilters().AnyAsync(ct))
        {
            if (cutoff.HasValue) return;
            throw new BusinessException(UploadErrorCodes.FileMissing);
        }
        // 同一内容可能同时失去多个文件引用。锁序固定，随后重新检查实际版本。
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            SELECT "Id" FROM "Blobs" WHERE "Id" IN
                (SELECT "BlobId" FROM "FileVersions" WHERE "FileId" = {id}) ORDER BY "Id" FOR UPDATE;
            UPDATE "Blobs" b SET "UnreferencedAt" = clock_timestamp()
            WHERE b."Id" IN (SELECT "BlobId" FROM "FileVersions" WHERE "FileId" = {id})
                AND NOT EXISTS (SELECT FROM "FileVersions" WHERE "BlobId" = b."Id" AND "FileId" <> {id});
            INSERT INTO retired_file_version(tenant, file_id, version_id)
                SELECT {_settings["File:Source:Tenant"] ?? ""}, "FileId", "Id" FROM "FileVersions" WHERE "FileId" = {id};
            DELETE FROM "FileVersions" WHERE "FileId" = {id};
            DELETE FROM "Files" WHERE "Id" = {id};
            """, ct);
    }
}
