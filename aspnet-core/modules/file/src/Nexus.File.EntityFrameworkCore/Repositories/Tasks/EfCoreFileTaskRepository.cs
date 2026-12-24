using Microsoft.EntityFrameworkCore;
using Nexus.File.Tasks;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.File.EntityFrameworkCore.Tasks;

public sealed class EfCoreFileTaskRepository : IFileTaskRepository, ITransientDependency
{
    private readonly IDbContextProvider<FileDbContext> _databases;

    public EfCoreFileTaskRepository(IDbContextProvider<FileDbContext> databases)
    {
        _databases = databases;
    }

    public async Task<FileTask[]> ClaimAsync(FileTaskGroup group, int limit, TimeSpan duration, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.FileTasks.FromSqlInterpolated($"""
            UPDATE "FileTasks" t
            SET "Status" = 'Running', "LeaseId" = gen_random_uuid(),
                "StartedAt" = COALESCE("StartedAt", clock_timestamp()),
                "ConcurrencyStamp" = gen_random_uuid()::text, "AvailableAt" = clock_timestamp() + {duration}
            FROM (
                SELECT "Id" FROM "FileTasks"
                WHERE "Type" = {group.ToString()} AND "Status" IN ('Pending', 'Running')
                    AND ("AvailableAt" IS NULL OR "AvailableAt" <= statement_timestamp())
                ORDER BY "CreationTime", "Id" LIMIT {limit} FOR UPDATE SKIP LOCKED
            ) AS batch
            WHERE t."Id" = batch."Id"
            RETURNING t.*
            """).AsNoTracking().ToArrayAsync(ct);
    }

    public async Task<bool> RenewAsync(FileTask task, TimeSpan duration, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "FileTasks" SET "AvailableAt" = clock_timestamp() + {duration}
            WHERE "Id" = {task.Id} AND "LeaseId" = {task.LeaseId} AND "Status" = 'Running'
                AND "AvailableAt" > clock_timestamp()
            """, ct) == 1;
    }

    public async Task<bool> CommitAsync(FileTask task, string? checkpoint, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        var done = checkpoint == null;
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "FileTasks" SET "Progress" = COALESCE({checkpoint}, "Progress"),
                "FinishedAt" = CASE WHEN {done} THEN clock_timestamp() END,
                "Status" = CASE WHEN {done} THEN 'Completed' ELSE 'Running' END,
                "LeaseId" = CASE WHEN {done} THEN NULL ELSE "LeaseId" END,
                "AvailableAt" = CASE WHEN {done} THEN NULL ELSE "AvailableAt" END,
                "ConcurrencyStamp" = gen_random_uuid()::text
            WHERE "Id" = {task.Id} AND "LeaseId" = {task.LeaseId} AND "Status" = 'Running'
                AND "AvailableAt" > clock_timestamp()
            """, ct) == 1;
    }

    public async Task<bool> FailAsync(FileTask task, string reason, TimeSpan? delay, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE "FileTasks" SET "LastError" = {reason}, "LeaseId" = NULL,
                "FinishedAt" = CASE WHEN NOT {delay.HasValue} THEN clock_timestamp() END,
                "Status" = {(delay.HasValue ? "Pending" : "Failed")},
                "RetryCount" = "RetryCount" + {(delay.HasValue ? 1 : 0)},
                "AvailableAt" = clock_timestamp() + {delay}::interval,
                "ConcurrencyStamp" = gen_random_uuid()::text
            WHERE "Id" = {task.Id} AND "LeaseId" = {task.LeaseId} AND "Status" = 'Running'
                AND "AvailableAt" > clock_timestamp()
            """, ct) == 1;
    }

    public async Task<FileTask?> LockAsync(Guid id, CancellationToken ct)
    {
        var db = await _databases.GetDbContextAsync();
        return await db.FileTasks.FromSqlInterpolated($"""SELECT * FROM "FileTasks" WHERE "Id" = {id} FOR UPDATE""")
            .SingleOrDefaultAsync(ct);
    }
}
