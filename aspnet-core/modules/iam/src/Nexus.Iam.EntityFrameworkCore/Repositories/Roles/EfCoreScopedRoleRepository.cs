using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

public sealed class EfCoreScopedRoleRepository : IScopedRoleRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;
    private readonly TimeProvider time;

    public EfCoreScopedRoleRepository(IDbContextProvider<IamDbContext> databases, TimeProvider time)
    {
        this.databases = databases;
        this.time = time;
    }

    public async Task<string> RoleNameAsync(Guid roleId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityRole>().Where(r => r.Id == roleId).Select(r => r.Name).SingleOrDefaultAsync(ct)
            ?? throw new BusinessException(IamErrorCodes.Missing);
    }

    public async Task AddAsync(ScopedRoleAssignment assignment, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        if (assignment.EndsAt == null && await db.ScopedRoleAssignments.AnyAsync(a =>
            a.UserId == assignment.UserId && a.EndsAt == null &&
            a.RoleId == assignment.RoleId && a.OrganizationId == assignment.OrganizationId && a.RevokedAt == null, ct))
            throw new BusinessException(IamErrorCodes.DuplicateRecord);
        db.ScopedRoleAssignments.Add(assignment);
    }

    private IQueryable<ScopedRoleAssignment> Active(IamDbContext db, Guid? userId) =>
        from a in db.ScopedRoleAssignments.Where(ScopedRoleAssignment.EffectiveAt(time.GetUtcNow()))
        join m in db.UserMemberships on a.UserId equals m.UserId
        join o in db.Organizations on a.OrganizationId equals o.Id
        join r in db.Set<IdentityRole>() on a.RoleId equals r.Id
        where (userId == null || a.UserId == userId) && o.Enabled && m.OrganizationIds.Contains(o.Id)
        select a;

    private static IQueryable<ScopedRoleAssignment> Visible(IQueryable<ScopedRoleAssignment> rows, AdminDelegation? scope)
    {
        if (scope == null) return rows;
        var organizations = scope.OrganizationIds;
        var roles = scope.AssignableRoleIds;
        return rows.Where(a => organizations.Contains(a.OrganizationId) && roles.Contains(a.RoleId) &&
            (scope.StartsAt == null || a.StartsAt >= scope.StartsAt && a.EndsAt <= scope.EndsAt));
    }

    public async Task<(long Total, List<ScopedRoleAssignment> Items)> ListAsync(Guid userId, int offset, int size, CancellationToken ct, AdminDelegation? scope = null)
    {
        var db = await databases.GetDbContextAsync();
        var query = Visible(Active(db, userId), scope).AsNoTracking().OrderBy(a => a.OrganizationId).ThenBy(a => a.Id);
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).ToListAsync(ct));
    }

    public async Task<(long Total, List<ScopedRoleAssignment> Items)> HistoryAsync(
        Guid userId, int offset, int size, CancellationToken ct, AdminDelegation? scope = null)
    {
        var db = await databases.GetDbContextAsync();
        var history = Visible(db.ScopedRoleAssignments.AsNoTracking().Where(a => a.UserId == userId), scope);
        return (await history.LongCountAsync(ct), await history.OrderByDescending(a => a.GrantedAt)
            .ThenByDescending(a => a.Id).Skip(offset).Take(size).ToListAsync(ct));
    }

    public async Task<ScopedRoleAssignment> GetAsync(Guid userId, Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.ScopedRoleAssignments.SingleOrDefaultAsync(a => a.Id == id && a.UserId == userId, ct)
            ?? throw new BusinessException(IamErrorCodes.Missing);
    }

    public async Task<List<ScopedRoleAssignment>> DepartingAsync(Guid userId, Guid[] remaining, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.ScopedRoleAssignments.Where(a =>
            a.UserId == userId && a.RevokedAt == null && !remaining.Contains(a.OrganizationId)).ToListAsync(ct);
    }

    public async Task<Dictionary<Guid, string>> OrganizationsAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Organizations.Where(o => o.Enabled &&
            db.UserMemberships.Any(m => m.UserId == userId && m.OrganizationIds.Contains(o.Id)))
            .OrderBy(o => o.Name).ThenBy(o => o.Id).ToDictionaryAsync(o => o.Id, o => o.Name, ct);
    }

    public async Task<List<Nexus.Iam.Organizations.Organization>> HierarchyAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Organizations.AsNoTracking().Where(o => o.Enabled).ToListAsync(ct);
    }

    public async Task<List<(Guid Role, Guid User, Guid? Organization, string Source, bool Visible)>> MembersAsync(
        Guid[] roles, AdminDelegation? boundary, Expression<Func<Guid, Guid, bool>>? range,
        int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var global = db.Set<IdentityUserRole>().Where(m => roles.Contains(m.RoleId))
            .Select(m => new { m.RoleId, m.UserId, Organization = (Guid?)null, Source = "global" });
        var assigned = Active(db, null).Where(m => roles.Contains(m.RoleId))
            .Select(m => new { m.RoleId, m.UserId, Organization = (Guid?)m.OrganizationId, Source = "assignment" });
        var positions = from member in db.UserMemberships
                        from position in db.Positions.Where(p => member.PositionIds.Contains(p.Id))
                        join org in db.Organizations on position.OrganizationId equals org.Id
                        from role in position.RoleIds
                        where org.Enabled && position.Enabled && member.OrganizationIds.Contains(org.Id) && roles.Contains(role)
                        select new { RoleId = role, member.UserId, Organization = (Guid?)org.Id, Source = "position" };
        var visible = db.Set<IdentityUser>().Where(u => !u.IsDeleted);
        if (range != null)
        {
            Expression<Func<IdentityUser, Guid>> primary = u =>
                db.UserMemberships.Where(m => m.UserId == u.Id).Select(m => m.PrimaryId).FirstOrDefault() ?? Guid.Empty;
            var user = primary.Parameters[0];
            visible = visible.Where(Expression.Lambda<Func<IdentityUser, bool>>(
                Expression.Invoke(range, primary.Body, Expression.Property(user, nameof(IdentityUser.Id))), user));
        }
        var allowed = boundary?.UserIds;
        var organizations = boundary?.OrganizationIds;
        var platform = EfCoreDelegationRepository.PlatformMembers(db);
        if (allowed != null) visible = visible.Where(u => allowed.Contains(u.Id) && !platform.Contains(u.Id));
        var members = await (from m in global.Concat(assigned).Concat(positions)
                             join user in db.Set<IdentityUser>() on m.UserId equals user.Id
                             where !user.IsDeleted
                             orderby m.UserId, m.RoleId, m.Organization, m.Source
                             select new
                             {
                                 m.RoleId, m.UserId, m.Organization, m.Source,
                                 Visible = (organizations == null || m.Organization.HasValue &&
                                     organizations.Contains(m.Organization.Value)) && visible.Any(u => u.Id == m.UserId)
                             }).Skip(offset).Take(size).ToListAsync(ct);
        return members.Select(m => (m.RoleId, m.UserId, m.Organization, m.Source, m.Visible)).ToList();
    }

    public async Task<List<RoleScope>> SourcesAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var global = db.Set<IdentityUserRole>().Where(m => m.UserId == userId)
            .Select(m => new { m.RoleId, OrganizationId = (Guid?)null, Origin = "global" });
        var scoped = Active(db, userId).Select(a => new { a.RoleId, OrganizationId = (Guid?)a.OrganizationId, Origin = "assignment" });
        var inherited = from member in db.UserMemberships
                        from position in db.Positions.Where(p => member.PositionIds.Contains(p.Id))
                        join org in db.Organizations on position.OrganizationId equals org.Id
                        from roleId in position.RoleIds
                        where member.UserId == userId && org.Enabled && position.Enabled && member.OrganizationIds.Contains(org.Id)
                        select new { RoleId = roleId, OrganizationId = (Guid?)org.Id, Origin = "position" };
        var sources = global.Concat(scoped).Concat(inherited);
        var grants = from source in sources
                     join r in db.Set<IdentityRole>() on source.RoleId equals r.Id
                     join g in db.Set<PermissionGrant>() on r.Name equals g.ProviderKey
                     where g.ProviderName == "R" && db.Applications.Any(app =>
                         app.Enabled && g.Name.StartsWith(app.Code + "."))
                     select new RoleScope(g.Name, source.OrganizationId, "", "", "", null, null, source.Origin);
        var result = await grants.ToListAsync(ct);
        var published = from source in sources
                        join role in db.Set<IdentityRole>() on source.RoleId equals role.Id
                        join state in db.RoleFeatures on role.Id equals state.RoleId
                        join app in db.Applications on state.Application equals app.Code
                        where app.Enabled
                        select new { source.OrganizationId, source.Origin, state.Application, State = state };
        var entries = await published.ToListAsync(ct);
        if (entries.Count == 0) return result;
        var applications = entries.Select(x => x.Application).Distinct().ToArray();
        var catalogs = await db.PermissionManifests.AsNoTracking()
            .Where(m => applications.Contains(m.Application))
            .GroupBy(m => new { m.Application, m.Module })
            .Select(group => group.OrderByDescending(m => m.Revision).First()).ToListAsync(ct);
        var available = catalogs.SelectMany(m => m.Read().GetProperty("features").EnumerateArray()
            .Select(f => (m.Application, f.GetProperty("code").GetString()!))).ToHashSet();
        foreach (var entry in entries)
            foreach (var feature in entry.State.Features)
                if (available.Contains((entry.Application, feature)))
                    result.Add(new RoleScope(entry.Application + ":" + feature, entry.OrganizationId, "", "", "", settings: entry.State, origin: entry.Origin));
        return result;
    }
}
