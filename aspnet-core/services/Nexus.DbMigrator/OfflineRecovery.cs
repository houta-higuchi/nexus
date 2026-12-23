using Microsoft.AspNetCore.Identity;
using Nexus.Iam;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

public sealed class OfflineRecovery(IdentityUserManager users, SessionService sessions,
    AdministratorGuard guard, IdentitySecurityLogManager audit) : ITransientDependency
{
    public async Task RunAsync(string name, string password)
    {
        await guard.LockAsync(CancellationToken.None);
        var admins = (await users.GetUsersInRoleAsync(AdministratorGuard.Role)).Where(u => u.IsActive).ToArray();
        if (admins.Length != 1 || admins[0].UserName != name)
            throw new InvalidOperationException("Recovery requires the sole active system administrator.");
        var user = admins[0];
        (await users.RemovePasswordAsync(user)).CheckErrors();
        (await users.AddPasswordAsync(user, password)).CheckErrors();
        (await users.SetLockoutEndDateAsync(user, null)).CheckErrors();
        (await users.ResetAccessFailedCountAsync(user)).CheckErrors();
        user.SetShouldChangePasswordOnNextLogin(true);
        (await users.UpdateAsync(user)).CheckErrors();
        await sessions.RevokeAfterPasswordResetAsync(user);
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus.DbMigrator", Action = "OfflineAdminRecovery",
            UserName = Environment.UserName, ExtraProperties = { ["TargetId"] = user.Id }
        });
    }
}
