using Nexus.File.Uploads;
using Microsoft.EntityFrameworkCore;
using Nexus.File.Files;
using Nexus.File.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Guids;

namespace Nexus.File.EntityFrameworkCore.Files;

public sealed class EfCoreCleanupRepository : ICleanupRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;
    private readonly IGuidGenerator _ids;

    public EfCoreCleanupRepository(IDbContextProvider<FileDbContext> databases, IGuidGenerator ids)
    {
        _databases = databases;
        _ids = ids;
    }

    public async Task ScheduleAsync(TimeSpan interval, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        if (!await db.Database.SqlQueryRaw<bool>("""SELECT pg_try_advisory_xact_lock(7113, 1) AS "Value" """).SingleAsync(ct))
            return;
        if (!await db.Database.SqlQuery<bool>($"""
            SELECT EXISTS (SELECT FROM "FileTasks" WHERE "Type" = 'Cleanup'
                AND ("Status" IN ('Pending', 'Running') OR "CreationTime" > statement_timestamp() - {interval})) AS "Value"
            """).SingleAsync(ct))
        {
            var id = _ids.Create();
            db.FileTasks.Add(new FileTask(id, id, FileTaskGroup.Cleanup));
        }
    }

    public async Task<Blob[]> ClaimBlobsAsync(Guid storageId, DateTime cutoff, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Blobs.FromSqlInterpolated($"""
            UPDATE "Blobs" b SET "Deleting" = true
            FROM (
                SELECT "Id" FROM "Blobs" b
                WHERE b."StorageId" = {storageId} AND "UnreferencedAt" <= {cutoff}
                    AND EXISTS (SELECT FROM "StorageInstances" WHERE "Id" = b."StorageId" AND "Status" IN ('Enabled', 'Draining'))
                    AND NOT EXISTS (SELECT FROM "FileVersions" WHERE "BlobId" = b."Id")
                ORDER BY "UnreferencedAt", "Id" LIMIT 500 FOR UPDATE SKIP LOCKED
            ) c WHERE b."Id" = c."Id" RETURNING b.*
            """).AsNoTracking().ToArrayAsync(ct);
    }

    public async Task RemoveBlobAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""DELETE FROM "Blobs" WHERE "Id" = {id} AND "Deleting" """, ct);
    }

    public async Task<UploadSession[]> ClaimSessionsAsync(Guid storageId, DateTime now, UploadRetention retention, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        // 跳过传输、请求事务、已登记的合并。锁内固定终态，后续写入须在共享锁内复核。
        var idle = TimeSpan.FromHours(retention.IdleHours);
        var terminal = TimeSpan.FromDays(retention.TerminalDays);
        var completed = TimeSpan.FromDays(retention.SessionDays);
        var ids = await db.Database.SqlQuery<Guid>($"""
            SELECT s."Id" AS "Value" FROM "UploadSessions" s WHERE s."StorageId" = {storageId} AND NOT "Cleaned"
                AND ("Status" IN ('Completed', 'Cancelled', 'Expired') OR COALESCE("ExpiresAt", "CreationTime" + {idle}) <= {now})
                AND EXISTS (SELECT FROM "StorageInstances" WHERE "Id" = s."StorageId" AND "Status" IN ('Enabled', 'Draining'))
                AND NOT EXISTS (SELECT FROM "FileTasks" WHERE "Type" = 'UploadMerge' AND "FileId" = s."Id"
                    AND "Status" IN ('Running', 'Pending'))
                ORDER BY "ExpiresAt", "Id" LIMIT 500 FOR UPDATE SKIP LOCKED
            """).ToArrayAsync(ct);
        if (ids.Length == 0) return [];
        var idleIds = await db.Database.SqlQuery<Guid>($"""
            SELECT id AS "Value" FROM unnest({ids}) id WHERE pg_try_advisory_xact_lock(hashtextextended(id::text, 7113))
            """).ToArrayAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "UploadSessions" SET "Status" = 'Expired',
                "ExpiresAt" = COALESCE("ExpiresAt", "CreationTime" + {idle}) + {terminal},
                "ConcurrencyStamp" = gen_random_uuid()::text
            WHERE "Id" = ANY({idleIds}) AND "Status" NOT IN ('Completed', 'Cancelled', 'Expired');
            UPDATE "UploadSessions" SET "ExpiresAt" = "CreationTime" +
                CASE WHEN "Status" = 'Completed' THEN {completed} ELSE {terminal} END
            WHERE "Id" = ANY({idleIds}) AND "ExpiresAt" IS NULL
            """, ct);
        return await db.UploadSessions.AsNoTracking().Where(s => idleIds.Contains(s.Id)).ToArrayAsync(ct);
    }

    public async Task<HashSet<Guid>> ProtectedSessionsAsync(Guid[] ids, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.UploadSessions.Where(s => ids.Contains(s.Id) &&
                db.Blobs.Any(b => b.StorageId == s.StorageId && b.ObjectKey == s.ObjectKey))
            .Select(s => s.Id).ToHashSetAsync(ct);
    }

    public async Task FinishSessionAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DELETE FROM "UploadParts" WHERE "UploadId" = {id};
            UPDATE "UploadSessions" SET "Cleaned" = true WHERE "Id" = {id}
            """, ct);
    }

    public async Task<string[]> CheckInventoryAsync(Guid storageId, string[] keys, string? next, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var orphans = await db.Database.SqlQuery<string>($"""
            SELECT k AS "Value" FROM unnest({keys}) k
            WHERE NOT EXISTS (SELECT FROM "Blobs" WHERE "StorageId" = {storageId} AND "ObjectKey" = k)
              AND NOT EXISTS (SELECT FROM "UploadSessions" WHERE "StorageId" = {storageId} AND "ObjectKey" = k)
            """).ToArrayAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "StorageInstances" SET "InventoryCursor" = {next} WHERE "Id" = {storageId}
            """, ct);
        return orphans;
    }

    public async Task PruneAsync(DateTime now, FileRetention policy, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            WITH removed AS (
                DELETE FROM "UploadSessions" WHERE "Id" IN
                    (SELECT "Id" FROM "UploadSessions" WHERE "Cleaned" AND "ExpiresAt" <= {now}
                     ORDER BY "ExpiresAt" LIMIT 500 FOR UPDATE SKIP LOCKED)
                RETURNING "Id"
            )
            DELETE FROM "UploadRequests" WHERE "Result" IS NULL AND "Id" IN (SELECT "Id" FROM removed);
            DELETE FROM "UploadRequests" WHERE "Id" IN
                (SELECT "Id" FROM "UploadRequests" WHERE "ExpiresAt" <= {now}
                 ORDER BY "ExpiresAt" LIMIT 500 FOR UPDATE SKIP LOCKED);
            DELETE FROM "FileOperationLogs" WHERE "FileId" IN
                (SELECT "FileId" FROM "FileOperationLogs" WHERE "Operation" = 'Purged' AND "OccurredAt" <= {policy.PurgedBefore(now)}
                 ORDER BY "OccurredAt" LIMIT 500);
            DELETE FROM "FileTasks" WHERE "Id" IN
                (SELECT "Id" FROM "FileTasks"
                 WHERE "FinishedAt" <= {policy.FinishedBefore(now)}
                    AND ("Status" IN ('Completed', 'Cancelled') OR ("Status" = 'Failed' AND
                        "Type" <> 'MergeTags' AND COALESCE("Progress", '') NOT LIKE 'DeleteDirectory%'))
                 ORDER BY "FinishedAt" LIMIT 500 FOR UPDATE SKIP LOCKED);
            """, ct);
        await PruneDirectoriesAsync(db, ct);
    }

    private static async Task PruneDirectoriesAsync(FileDbContext db, CancellationToken ct)
    {
        // 与归档、目录结构变更互斥。获取叶子行锁后再用新快照复核来源与配置。
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(7107, 1)", ct);
        var candidates = await db.Database.SqlQueryRaw<Guid>("""
            SELECT d."Id" AS "Value" FROM "Directories" d
            WHERE d."CreationSource" = 'ArchiveRule' AND NOT d."ManuallyConfigured"
              AND NOT EXISTS (SELECT FROM "Directories" WHERE "ParentId" = d."Id")
              AND NOT EXISTS (SELECT FROM "FileDirectories" WHERE "DirectoryId" = d."Id")
              AND NOT EXISTS (SELECT FROM "ArchiveRules" WHERE "RootDirectoryId" = d."Id")
              AND NOT EXISTS (SELECT FROM "ArchiveRuleDirectories" WHERE "DirectoryId" = d."Id")
              AND NOT EXISTS (SELECT FROM "FileTasks" WHERE "Type" = 'BatchFiles' AND "Progress" LIKE 'DeleteDirectory%'
                  AND "Status" IN ('Pending','Running','Paused','Failed') AND "FileId" = d."Id")
            ORDER BY d."Id" LIMIT 500 FOR UPDATE OF d SKIP LOCKED
            """).ToArrayAsync(ct);
        if (candidates.Length == 0) return;
        await db.Directories.Where(d => candidates.Contains(d.Id) && d.CreationSource == "ArchiveRule" &&
            !d.ManuallyConfigured && !db.Directories.Any(child => child.ParentId == d.Id) &&
            !db.FileDirectories.Any(link => link.DirectoryId == d.Id) &&
            !db.ArchiveRules.Any(rule => rule.RootDirectoryId == d.Id) &&
            !db.ArchiveRuleDirectories.Any(link => link.DirectoryId == d.Id)).ExecuteDeleteAsync(ct);
    }
}
