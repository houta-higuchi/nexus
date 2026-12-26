using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Errors;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

public sealed class EfCoreDelegationRepository : IDelegationRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreDelegationRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<AdminDelegation?> FindAsync(Guid managerId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.AdminDelegations.AsNoTracking().SingleOrDefaultAsync(x => x.ManagerId == managerId, ct);
    }

    public async Task<bool> IsPlatformAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await PlatformMembers(db).ContainsAsync(userId, ct);
    }

    internal static IQueryable<Guid> PlatformMembers(IamDbContext db) =>
        from m in db.Set<IdentityUserRole>()
        join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
        where r.Name == AdministratorGuard.Role select m.UserId;

    public async Task<(long Total, List<RowPolicy> Items)> PoliciesAsync(int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = db.RowPolicies.AsNoTracking().OrderBy(p => p.Application).ThenBy(p => p.Name);
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).ToListAsync(ct));
    }

    internal static IQueryable<Guid> ManagementRoles(IamDbContext db) =>
        from role in db.Set<IdentityRole>()
        join grant in db.Set<PermissionGrant>() on role.Name equals grant.ProviderKey
        where grant.ProviderName == "R" && grant.Name.StartsWith("IAM.") && grant.Name != "IAM.Access"
        select role.Id;

    public async Task<bool> IsBusinessRoleAsync(Guid roleId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return !await ManagementRoles(db).ContainsAsync(roleId, ct);
    }

    public async Task<List<RoleFeatures>> FeaturesAsync(string application, Guid[] roles, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.RoleFeatures.AsNoTracking()
            .Where(r => r.Application == application && roles.Contains(r.RoleId)).ToListAsync(ct);
    }

    public async Task<bool> HasOtherRolesAsync(string application, string[] features, Guid[] allowed, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.RoleFeatures.AnyAsync(r => r.Application == application && !allowed.Contains(r.RoleId) &&
            r.Features.Any(feature => features.Contains(feature)), ct);
    }

    public async Task<Guid[]> PolicyRolesAsync(string application, string scope, int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.RoleFeatures.FromSqlInterpolated($"""
            SELECT r.* FROM "RoleFeatures" r
            WHERE r."Application" = {application}
            AND EXISTS (SELECT FROM jsonb_each_text(r."Ranges") p WHERE p.value = {scope})
            """).OrderBy(r => r.RoleId).Select(r => r.RoleId).Skip(offset).Take(size).ToArrayAsync(ct);
    }

    public async Task<Guid[]> BeneficiaryRolesAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var direct = db.Set<IdentityUserRole>().Where(m => m.UserId == userId).Select(m => m.RoleId);
        // Include scheduled grants. Editing a role before its start must not bypass the guard.
        var scoped = db.ScopedRoleAssignments.Where(a => a.UserId == userId && a.RevokedAt == null &&
            (a.EndsAt == null || now < a.EndsAt)).Select(a => a.RoleId);
        var inherited = from member in db.UserMemberships
                        from position in db.Positions.Where(p => member.PositionIds.Contains(p.Id))
                        from roleId in position.RoleIds
                        where member.UserId == userId && position.Enabled
                        select roleId;
        return await direct.Union(scoped).Union(inherited).ToArrayAsync(ct);
    }

    public async Task<bool> HasRolesAsync(Guid userId, string[] roles, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var names = roles.Distinct().ToArray();
        return await (from member in db.Set<IdentityUserRole>()
                      join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
                      where member.UserId == userId && names.Contains(role.Name)
                      select role.Id).CountAsync(ct) == names.Length;
    }

    public async Task SaveAsync(AdminDelegation scope, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var users = scope.UserIds.Append(scope.ManagerId).Distinct().ToArray();
        var roles = scope.RoleIds.Union(scope.AssignableRoleIds).ToArray();
        var members = PlatformMembers(db);
        if (await ManagementRoles(db).AnyAsync(r => scope.AssignableRoleIds.Contains(r), ct) ||
            await db.Set<IdentityUser>().CountAsync(u => users.Contains(u.Id) && !u.IsDeleted &&
                !members.Contains(u.Id), ct) != users.Length ||
            await db.Set<IdentityRole>().CountAsync(r => roles.Contains(r.Id) &&
                r.Name != AdministratorGuard.Role, ct) != roles.Length ||
            await db.Organizations.CountAsync(o => scope.OrganizationIds.Contains(o.Id) && o.Enabled, ct)
                != scope.OrganizationIds.Length ||
            await db.Applications.CountAsync(a => scope.Applications.Contains(a.Code), ct) != scope.Applications.Length ||
            await db.RowPolicies.CountAsync(p => scope.PolicyIds.Contains(p.Id) &&
                scope.Applications.Contains(p.Application), ct) != scope.PolicyIds.Length)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var current = await db.AdminDelegations.SingleOrDefaultAsync(d => d.ManagerId == scope.ManagerId, ct);
        if ((current?.Version ?? 0) != scope.Version - 1)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        if (current == null) db.AdminDelegations.Add(scope);
        else db.Entry(current).CurrentValues.SetValues(scope);
    }
}
