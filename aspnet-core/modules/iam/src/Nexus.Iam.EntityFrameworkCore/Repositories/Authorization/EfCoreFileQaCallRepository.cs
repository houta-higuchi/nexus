using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore.Authorization;

public sealed class EfCoreFileQaCallRepository : IFileQaCallRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreFileQaCallRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<bool> IssueAsync(Guid id, Guid chain, DateTimeOffset expiresAt, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Set<FileQaCall>().Where(c => c.ExpiresAt <= now).ExecuteDeleteAsync(ct);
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

    public async Task<bool> ExclusiveRoleAsync(Guid roleId, Guid machine, CancellationToken ct) =>
        !await (await databases.GetDbContextAsync()).Machines
            .AnyAsync(m => m.Id != machine && m.RoleIds.Contains(roleId), ct);
}
