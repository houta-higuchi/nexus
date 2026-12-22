using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Timing;

namespace Nexus.Iam;

public sealed class AdministratorGuard(IDbContextProvider<IamDbContext> databases, IClock clock) : ITransientDependency
{
    public const string Role = "系统管理员";

    // User and membership mutations must hold this lock through the same transaction's commit.
    public async Task LockAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Nexus.Iam.Administrators'))", ct);
    }

    public async Task<bool> CanRemoveAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var administrators = from u in db.Set<IdentityUser>()
                             join m in db.Set<IdentityUserRole>() on u.Id equals m.UserId
                             join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                             where !u.IsDeleted && r.Name == Role && u.IsActive select u;
        if (!await administrators.AnyAsync(u => u.Id == userId, ct)) return true;
        var now = new DateTimeOffset(clock.Now);
        return await administrators.AnyAsync(u => u.Id != userId &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now), ct);
    }
}
