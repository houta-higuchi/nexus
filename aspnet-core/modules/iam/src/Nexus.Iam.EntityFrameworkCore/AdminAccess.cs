using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

public sealed class AdminAccess(IDbContextProvider<IamDbContext> databases, Volo.Abp.Users.ICurrentUser actor) : ITransientDependency
{
    public async Task RequireAsync(CancellationToken ct, params string[] operations)
    {
        if (actor.IsAuthenticated && actor.Id is { } id)
        {
            var db = await databases.GetDbContextAsync();
            if (await db.Set<IdentityUser>().AnyAsync(u => u.Id == id && u.IsActive && !u.IsDeleted, ct)
                && await db.Applications.AnyAsync(a => a.Code == "IAM" && a.Enabled, ct)
                && operations.All((await PermissionsAsync(id, "IAM", ct)).Contains)) return;
        }
        throw new Volo.Abp.Authorization.AbpAuthorizationException();
    }

    public void RequireOwner(Guid? id)
    {
        if (!actor.IsAuthenticated || actor.Id == null || actor.Id != id)
            throw new Volo.Abp.Authorization.AbpAuthorizationException();
    }

    private static IQueryable<string> Grants(IamDbContext db, Guid userId) =>
        from member in db.Set<IdentityUserRole>()
        join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
        join grant in db.Set<PermissionGrant>() on role.Name equals grant.ProviderKey
        where member.UserId == userId && grant.ProviderName == "R"
        select grant.Name;

    public async Task<List<ApplicationInput>> ApplicationsAsync(Guid userId, int page, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var grants = Grants(db, userId);
        return await db.Applications.AsNoTracking()
            .Where(app => app.Enabled && grants.Contains(app.Code + ".Access"))
            .OrderBy(app => app.Name).ThenBy(app => app.Code).Skip((page - 1) * 50).Take(50)
            .Select(app => new ApplicationInput(app.Code, app.Name, app.Home, app.Icon, app.Enabled)).ToListAsync(ct);
    }

    public async Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default)
    {
        var names = await Grants(await databases.GetDbContextAsync(), userId).Where(n => n.StartsWith(code + ".")).Distinct().ToListAsync(ct);
        return InitialPermissions.ForApplication(code, names);
    }
}
