using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Applications;
using Nexus.Iam.Authorization;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

public sealed class EfCoreRoleRepository : IRoleRepository, ITransientDependency
{
    private readonly AuthorizationCache cache;
    private readonly IDbContextProvider<IamDbContext> databases;
    private readonly Volo.Abp.Guids.IGuidGenerator ids;

    public EfCoreRoleRepository(IDbContextProvider<IamDbContext> databases, Volo.Abp.Guids.IGuidGenerator ids,
        AuthorizationCache cache)
    {
        this.databases = databases;
        this.ids = ids;
        this.cache = cache;
    }

    private static IQueryable<string> Grants(IamDbContext db, Guid userId) =>
        from member in db.Set<IdentityUserRole>()
        join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
        join grant in db.Set<PermissionGrant>() on role.Name equals grant.ProviderKey
        where member.UserId == userId && grant.ProviderName == "R"
        select grant.Name;

    public async Task<Dictionary<string, HashSet<string>>> RoleFeaturesAsync(string application, string[] features,
        CancellationToken ct, Guid[]? allowed = null)
    {
        if (features.Length == 0) return [];
        var db = await databases.GetDbContextAsync();
        var query = from grant in db.RoleFeatures.AsNoTracking()
                    join role in db.Set<IdentityRole>() on grant.RoleId equals role.Id
                    where (allowed == null || allowed.Contains(role.Id)) && grant.Application == application && grant.Features.Any(feature => features.Contains(feature))
                    select new { role.Name, grant.Features };
        return await query.ToDictionaryAsync(x => x.Name, x => x.Features.ToHashSet(StringComparer.Ordinal), ct);
    }

    public async Task<RoleFeatures?> FeaturesAsync(Guid roleId, string application, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.RoleFeatures.SingleOrDefaultAsync(x => x.RoleId == roleId && x.Application == application, ct);
    }

    public async Task<List<RowPolicy>> PoliciesAsync(string application, CancellationToken ct, string[]? names = null)
    {
        if (names is { Length: 0 }) return [];
        var db = await databases.GetDbContextAsync();
        var query = db.RowPolicies.Where(p => p.Application == application);
        if (names != null) query = query.AsNoTracking().Where(p => names.Contains(p.Name));
        return await query.OrderBy(p => p.Name).ToListAsync(ct);
    }

    public async Task AddAsync(RowPolicy policy)
    {
        var db = await databases.GetDbContextAsync();
        db.RowPolicies.Add(policy);
    }

    public async Task AddAsync(RoleFeatures features)
    {
        var db = await databases.GetDbContextAsync();
        db.RoleFeatures.Add(features);
    }

    public async Task<HashSet<string>> DirectFeaturesAsync(Guid userId, string application, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var sources = from member in db.Set<IdentityUserRole>()
                      join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
                      join assigned in db.RoleFeatures on role.Id equals assigned.RoleId
                      where member.UserId == userId && assigned.Application == application
                      select assigned.Features;
        return (await sources.ToListAsync(ct)).SelectMany(x => x).ToHashSet(StringComparer.Ordinal);
    }

    public async Task<bool> AllExistAsync(string[] requested, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityRole>().CountAsync(r => requested.Contains(r.Name), ct) == requested.Length;
    }

    public async Task<string[]> AccessNamesAsync(int offset, int count, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Applications.OrderBy(a => a.Code).Skip(offset).Take(count)
            .Select(a => a.Code + ApplicationGrants.AccessSuffix).ToArrayAsync(ct);
    }

    public async Task<bool> AllApplicationsExistAsync(string[] requested, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Applications.CountAsync(a => requested.Contains(a.Code + ApplicationGrants.AccessSuffix), ct) == requested.Length;
    }

    public async Task<List<MandatoryPolicy>> MandatoryAsync(string application, string module, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.MandatoryPolicies.Where(p => p.Application == application && p.Module == module).ToListAsync(ct);
    }

    public async Task AddAsync(MandatoryPolicy policy)
    {
        var db = await databases.GetDbContextAsync();
        db.MandatoryPolicies.Add(policy);
    }

    public async Task<bool> HasMandatoryRoleAsync(string[] names, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<PermissionGrant>().AnyAsync(g => g.ProviderName == "R" &&
            names.Contains(g.ProviderKey) && g.Name == ApplicationGrants.MandatoryPolicies, ct);
    }

    public async Task<(long Total, List<RoleGrants> Items)> ListAsync(int offset, int size, CancellationToken ct, Guid[]? allowed = null, bool businessOnly = false)
    {
        var db = await databases.GetDbContextAsync();
        var rows = db.Set<IdentityRole>().AsQueryable();
        if (allowed != null) rows = rows.Where(r => allowed.Contains(r.Id));
        if (businessOnly)
        {
            var management = EfCoreDelegationRepository.ManagementRoles(db);
            rows = rows.Where(r => !management.Contains(r.Id));
        }
        var query = rows.OrderBy(r => r.Name).ThenBy(r => r.Id);
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).Select(r => new RoleGrants(
            r.Id, r.Name,
            db.Set<PermissionGrant>().Where(g => g.ProviderName == "R" && g.ProviderKey == r.Name)
                .OrderBy(g => g.Name).Select(g => g.Name).ToArray()
        )).ToListAsync(ct));
    }

    public async Task<string[]> PermissionsAsync(Guid roleId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await (from r in db.Set<IdentityRole>()
                      join grant in db.Set<PermissionGrant>() on r.Name equals grant.ProviderKey
                      where r.Id == roleId && grant.ProviderName == "R"
                      select grant.Name).ToArrayAsync(ct);
    }

    public async Task<string[]> ReplaceGrantsAsync(string name, string[] desired, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var current = await db.Set<PermissionGrant>().Where(g => g.ProviderName == "R" && g.ProviderKey == name)
            .ToListAsync(ct);
        db.RemoveRange(current.Where(g => !desired.Contains(g.Name)));
        foreach (var permission in desired.Except(current.Select(g => g.Name)))
            db.Add(new PermissionGrant(ids.Create(), permission, "R", name));
        return current.Select(g => g.Name).ToArray();
    }

    public async Task<List<string>> GrantsAsync(Guid userId, string code, CancellationToken ct, bool cacheable = true)
    {
        var db = await databases.GetDbContextAsync();
        Task<List<string>> LoadAsync() => Grants(db, userId).Where(n => n.StartsWith(code + ".")
            && db.Applications.Any(app => app.Code == code && app.Enabled)
            && db.Set<IdentityUser>().Any(user => user.Id == userId && user.IsActive && !user.IsDeleted))
            .Distinct().ToListAsync(ct);
        return cacheable ? await cache.GetAsync(db, userId, code, LoadAsync, ct) : await LoadAsync();
    }

    public async Task<List<BusinessApplication>> AccessibleAsync(Guid userId, int page, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var grants = Grants(db, userId);
        return await db.Applications.AsNoTracking()
            .Where(app => app.Enabled && grants.Contains(app.Code + ApplicationGrants.AccessSuffix))
            .OrderBy(app => app.Name).ThenBy(app => app.Code).Skip((page - 1) * 50).Take(50).ToListAsync(ct);
    }

    public async Task<bool> IsActiveAsync(Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityUser>().AnyAsync(u => u.Id == id && u.IsActive && !u.IsDeleted, ct)
            && await db.Applications.AnyAsync(a => a.Code == "IAM" && a.Enabled, ct);
    }
}
