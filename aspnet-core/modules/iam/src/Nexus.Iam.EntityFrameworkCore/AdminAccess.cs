using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

public sealed class AdminAccess(IDbContextProvider<IamDbContext> databases) : ITransientDependency
{
    public async Task<bool> HasPermissionAsync(Guid userId, string permission, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await (from member in db.Set<IdentityUserRole>()
                      join role in db.Set<IdentityRole>() on member.RoleId equals role.Id
                      join grant in db.Set<PermissionGrant>() on role.Name equals grant.ProviderKey
                      where member.UserId == userId && grant.ProviderName == "R" && grant.Name == permission
                      select grant.Id).AnyAsync(ct);
    }
}
