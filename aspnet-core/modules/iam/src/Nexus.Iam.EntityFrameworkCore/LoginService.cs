using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Timing;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam;

public sealed class LoginService(IdentityUserManager users, IOpenIddictApplicationManager clients,
    IDbContextProvider<IamDbContext> databases, IPermissionGrantRepository permissions,
    IdentitySecurityLogManager audit, IClock clock) : ITransientDependency
{
    public async Task<BusinessApplication?> ResolveAsync(string id, string callback, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(callback)) return null;
        var client = await clients.FindByClientIdAsync(id, ct);
        if (client == null || !(await clients.GetRedirectUrisAsync(client, ct)).Contains(callback, StringComparer.Ordinal))
            return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        if (!properties.TryGetValue("application", out var code)) return null;
        return await (await databases.GetDbContextAsync()).Applications.FindAsync([code.GetString()], ct);
    }

    public async Task<bool> HasAccessAsync(User user, string? code)
    {
        if (!user.IsActive || await users.IsLockedOutAsync(user) || user.ShouldChangePasswordOnNextLogin
            || user.TwoFactorEnabled || await users.IsInRoleAsync(user, "系统管理员")) return false;
        if (code == null) return true;
        if ((await (await databases.GetDbContextAsync()).Applications.FindAsync(code))?.Enabled != true) return false;
        return (await GetPermissionsAsync(user, code)).Contains(code + ".Access");
    }

    public async Task<HashSet<string>> GetPermissionsAsync(User user, string code)
    {
        var grants = new HashSet<string>(StringComparer.Ordinal);
        foreach (var role in await users.GetRolesAsync(user))
            foreach (var grant in await permissions.GetListAsync("R", role))
                if (grant.Name.StartsWith(code + ".", StringComparison.Ordinal))
                    grants.Add(grant.Name);
        return grants;
    }

    public async Task<(User? User, int Status)> LoginAsync(string name, string password, string? code)
    {
        var user = string.IsNullOrWhiteSpace(name) ? null : await users.FindByNameAsync(name);
        var reason = user switch
        {
            null => "UnknownUser",
            { IsActive: false } => "Disabled",
            _ when await users.IsLockedOutAsync(user) => "Locked",
            _ when string.IsNullOrEmpty(password) || !await users.CheckPasswordAsync(user, password) => "BadPassword",
            _ when user.ShouldChangePasswordOnNextLogin || user.TwoFactorEnabled ||
                await users.IsInRoleAsync(user, "系统管理员") => "AdditionalSteps",
            _ when !await HasAccessAsync(user, code) => "AccessDenied",
            _ => "Success"
        };
        if (reason == "Success")
        {
            user!.SetProperty("LastLoginTime", clock.Now);
            (await users.UpdateAsync(user!)).CheckErrors();
        }
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = reason, UserName = name, ClientId = code
        });
        return (user, reason switch { "Success" => 200, "AdditionalSteps" => 409, "AccessDenied" => 403, _ => 401 });
    }

    public async Task<User?> FindAuthorizedAsync(string subject, string code)
    {
        var user = await users.FindByIdAsync(subject);
        return user != null && await HasAccessAsync(user, code) ? user : null;
    }
}
