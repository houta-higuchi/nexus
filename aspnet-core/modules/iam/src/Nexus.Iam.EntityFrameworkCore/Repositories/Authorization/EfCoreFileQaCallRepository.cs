using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Uow;

namespace Nexus.Iam.EntityFrameworkCore.Authorization;

public sealed class EfCoreFileQaCallRepository : IFileQaCallRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;
    private readonly IUnitOfWorkManager units;

    public EfCoreFileQaCallRepository(IDbContextProvider<IamDbContext> databases, IUnitOfWorkManager units)
    {
        this.databases = databases;
        this.units = units;
    }

    public async Task<bool> IssueAsync(Guid id, Guid chain, DateTimeOffset expiresAt, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // Cleanup must not write through an older repeatable-read authorization snapshot.
        // Keep issuance and consumption in the caller's original transaction.
        if (await db.Set<FileQaCall>().AnyAsync(c => c.ExpiresAt <= now, ct))
        {
            using var cleanup = units.Begin(requiresNew: true, isTransactional: false);
            var current = await databases.GetDbContextAsync();
            await current.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM "FileQaCalls" WHERE "Id" IN (
                    SELECT "Id" FROM "FileQaCalls" WHERE "ExpiresAt" <= {now}
                    ORDER BY "ExpiresAt" LIMIT 100 FOR UPDATE SKIP LOCKED
                )
                """, ct);
            await cleanup.CompleteAsync(ct);
        }
        return await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO "FileQaCalls" ("Id", "Chain", "ExpiresAt", "Used")
            VALUES ({id}, {chain}, {expiresAt}, FALSE) ON CONFLICT DO NOTHING
            """, ct) == 1;
    }

    public async Task<bool> ConsumeAsync(Guid id, Guid chain, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<FileQaCall>().Where(c => c.Id == id && c.Chain == chain && !c.Used && c.ExpiresAt > now)
            .ExecuteUpdateAsync(update => update.SetProperty(c => c.Used, true), ct) == 1;
    }
}
