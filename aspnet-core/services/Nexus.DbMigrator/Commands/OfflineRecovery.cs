using Microsoft.AspNetCore.Identity;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.DbMigrator.Commands;

public sealed class OfflineRecovery : ITransientDependency
{
    private readonly IdentityUserManager users;
    private readonly SessionRevocation sessions;
    private readonly AdministratorGuard guard;
    private readonly IdentitySecurityLogManager audit;

    public OfflineRecovery(
        IdentityUserManager users,
        SessionRevocation sessions,
        AdministratorGuard guard,
        IdentitySecurityLogManager audit)
    {
        this.users = users;
        this.sessions = sessions;
        this.guard = guard;
        this.audit = audit;
    }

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
