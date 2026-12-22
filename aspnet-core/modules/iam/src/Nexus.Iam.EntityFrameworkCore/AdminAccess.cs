using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

public sealed class AdminAccess(IDbContextProvider<IamDbContext> databases) : ITransientDependency
{
    private static IQueryable<string> Grants(IamDbContext db, Guid userId) =>
        from member in db.Set<IdentityUserRole>()
        join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
        join grant in db.Set<PermissionGrant>() on role.Name equals grant.ProviderKey
        where member.UserId == userId && grant.ProviderName == "R"
        select grant.Name;

    public async Task<List<BusinessApplication>> ApplicationsAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var grants = Grants(db, userId);
        return await db.Applications.AsNoTracking()
            .Where(app => app.Enabled && grants.Contains(app.Code + ".Access"))
            .OrderBy(app => app.Name).ThenBy(app => app.Code).ToListAsync(ct);
    }

    public async Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default)
    {
        var names = await Grants(await databases.GetDbContextAsync(), userId).Distinct().ToListAsync(ct);
        return InitialPermissions.ForApplication(code, names);
    }
}
