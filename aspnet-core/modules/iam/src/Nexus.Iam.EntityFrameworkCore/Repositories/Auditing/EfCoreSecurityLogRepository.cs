using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Auditing;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Auditing;

public sealed class EfCoreSecurityLogRepository : ISecurityLogRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreSecurityLogRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    private static IQueryable<IdentitySecurityLog> Events(IamDbContext db) =>
        db.Set<IdentitySecurityLog>().AsNoTracking()
            .Where(x => x.Identity == "Nexus" || x.Identity == "Nexus.DbMigrator");

    public async Task PurgeAsync(DateTime cutoff, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await Events(db).Where(x => x.CreationTime < cutoff).ExecuteDeleteAsync(ct);
    }

    public async Task<List<IdentitySecurityLog>> RecentAsync(Guid owner, string[] actions, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await Events(db).Where(x => x.UserId == owner && actions.Contains(x.Action!))
            .OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id).Take(20).ToListAsync(ct);
    }

    public async Task<List<IdentitySecurityLog>> ListAsync(string? requestId, int page, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = Events(db);
        if (!string.IsNullOrEmpty(requestId)) query = query.Where(x => x.CorrelationId == requestId);
        return await query.OrderByDescending(x => x.CreationTime).ThenByDescending(x => x.Id)
            .Skip((page - 1) * 20).Take(20).ToListAsync(ct);
    }
}
