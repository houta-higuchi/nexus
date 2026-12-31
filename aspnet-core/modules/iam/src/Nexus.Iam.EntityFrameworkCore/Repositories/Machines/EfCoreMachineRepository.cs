using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Nexus.Iam.Machines;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Machines;

public sealed class EfCoreMachineRepository : IMachineRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreMachineRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task AddAsync(MachineIdentity identity)
    {
        var db = await databases.GetDbContextAsync();
        db.Machines.Add(identity);
    }

    public async Task<MachineIdentity?> FindAsync(Guid id, CancellationToken ct) =>
        await (await databases.GetDbContextAsync()).Machines.SingleOrDefaultAsync(m => m.Id == id, ct);

    public async Task<MachineIdentity?> ByClientAsync(string clientId, CancellationToken ct) =>
        await (await databases.GetDbContextAsync()).Machines.AsNoTracking()
            .SingleOrDefaultAsync(m => m.ClientId == clientId && m.Enabled, ct);

    public async Task<(long Total, List<MachineIdentity> Items)> ListAsync(int offset, int size, CancellationToken ct,
        AdminDelegation? scope = null)
    {
        var db = await databases.GetDbContextAsync();
        var machines = db.Machines.AsNoTracking();
        if (scope != null)
        {
            var factories = scope.OrganizationIds;
            var applications = scope.Applications;
            machines = machines.Where(m => m.Kind != "factoryGateway" && m.Kind != "device" ||
                m.OrganizationId.HasValue && factories.Contains(m.OrganizationId.Value) && applications.Contains(m.Application));
        }
        return (await machines.LongCountAsync(ct), await machines
            .OrderBy(m => m.ClientId).Skip(offset).Take(size).ToListAsync(ct));
    }

    public async Task<(long Total, List<RoleFeatures> Items)> ChoicesAsync(int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = from a in db.RoleFeatures.AsNoTracking()
                      join role in db.Set<IdentityRole>() on a.RoleId equals role.Id
                      where a.MachineSubjects != null && a.MachineSubjects.Length > 0
                      orderby role.Name, role.Id, a.Application
                      select a;
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).ToListAsync(ct));
    }

    private static IQueryable<RoleFeatures> Eligible(IamDbContext db, string kind, Guid[] ids) =>
        from assignments in db.RoleFeatures.AsNoTracking()
        join role in db.Set<IdentityRole>() on assignments.RoleId equals role.Id
        where ids.Contains(role.Id) && assignments.MachineSubjects != null && assignments.MachineSubjects.Contains(kind)
        select assignments;

    public async Task<bool> WithinApplicationsAsync(string kind, Guid[] roleIds, string[] applications, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return !await Eligible(db, kind, roleIds).AnyAsync(role => !applications.Contains(role.Application), ct);
    }

    public async Task<bool> IsFactoryAsync(Guid organizationId, CancellationToken ct) =>
        await (await databases.GetDbContextAsync()).Organizations.AnyAsync(
            node => node.Id == organizationId && node.Kind == "工厂" && node.Enabled, ct);

    public async Task<bool> IsDedicatedAsync(Guid roleId, Guid machine, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Machines.AnyAsync(m => m.Id == machine && m.Enabled && m.RoleIds.Contains(roleId) &&
            !db.Machines.Any(other => other.Id != machine && other.RoleIds.Contains(roleId)) &&
            !db.Set<IdentityUserRole>().Any(grant => grant.RoleId == roleId) &&
            !db.ScopedRoleAssignments.Any(grant => grant.RoleId == roleId && grant.RevokedAt == null) &&
            !db.Positions.Any(position => position.RoleIds.Contains(roleId)), ct);
    }

    public async Task<bool> EligibleAsync(string kind, Guid[] roleIds, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await Eligible(db, kind, roleIds).Select(x => x.RoleId).Distinct().CountAsync(ct) == roleIds.Length;
    }

    public async Task<List<RoleFeatures>> AuthorizedRolesAsync(MachineIdentity identity, string application, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var roles = Eligible(db, identity.Kind, identity.RoleIds).Where(r => r.Application == application);
        var access = application + ApplicationGrants.AccessSuffix;
        return await roles.Where(_ => roles.Any(r => db.Set<PermissionGrant>().Any(g =>
            g.ProviderName == "R" && g.ProviderKey == r.RoleName && g.Name == access))).ToListAsync(ct);
    }
}
