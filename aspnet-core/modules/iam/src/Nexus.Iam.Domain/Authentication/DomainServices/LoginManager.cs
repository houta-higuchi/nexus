using Microsoft.AspNetCore.Identity;
using Nexus.Iam.Applications;
using Nexus.Iam.Authorization;
using Nexus.Iam.Sessions;
using Nexus.Iam.Users;
using Volo.Abp.Data;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam.Authentication;

public class LoginManager : DomainService
{
    private readonly IdentityUserManager users;
    private readonly IUserStore<User> store;
    private readonly TimeProvider time;
    private readonly IApplicationRepository applications;
    private readonly IUserDirectoryRepository directory;
    private readonly ApplicationAccess permissions;
    private readonly SessionRevocation sessions;
    private readonly IClock clock;

    public LoginManager(
        IdentityUserManager users,
        IUserStore<User> store,
        TimeProvider time,
        IApplicationRepository applications,
        IUserDirectoryRepository directory,
        ApplicationAccess permissions,
        SessionRevocation sessions,
        IClock clock)
    {
        this.users = users;
        this.store = store;
        this.time = time;
        this.applications = applications;
        this.directory = directory;
        this.permissions = permissions;
        this.sessions = sessions;
        this.clock = clock;
    }

    private bool IsLocked(User user) => user.LockoutEnabled && user.LockoutEnd > time.GetUtcNow();

    public async Task<bool> HasAccessAsync(User user, string? code, CancellationToken ct)
    {
        if (!user.IsActive || IsLocked(user) || user.ShouldChangePasswordOnNextLogin) return false;
        return await CanEnterAsync(user, code, ct);
    }

    private async Task<bool> CanEnterAsync(User user, string? code, CancellationToken ct)
    {
        if (code == null) return true;
        if ((await applications.FindAsync(code, ct))?.Enabled != true) return false;
        return (await permissions.PermissionsAsync(user.Id, code, ct)).Contains(code + ApplicationGrants.AccessSuffix);
    }

    public async Task<LoginResult> AuthenticateAsync(
        string name, string password, string? code, string? newPassword, CancellationToken ct)
    {
        // Serialize attempts across replicas before reading the user's failure count.
        await directory.LockLoginAsync(users.NormalizeName(name), ct);
        var user = string.IsNullOrWhiteSpace(name) ? null : await users.FindByNameAsync(name);
        var reason = user switch
        {
            null => "UnknownUser",
            { IsActive: false } => "Disabled",
            _ when IsLocked(user) => "Locked",
            _ when string.IsNullOrEmpty(password) || !await users.CheckPasswordAsync(user, password) => "BadPassword",
            _ when !await CanEnterAsync(user, code, ct) => "AccessDenied",
            _ when user.ShouldChangePasswordOnNextLogin => "AdditionalSteps",
            _ => "Success"
        };
        bool invalidPasswordChange = false;
        string? change = null;
        if (reason == "AdditionalSteps" && user != null)
        {
            if (newPassword == null || newPassword == password || !await AcceptsPasswordAsync(user, newPassword))
                invalidPasswordChange = newPassword != null;
            else
            {
                (await users.ChangePasswordAsync(user, password, newPassword)).CheckErrors();
                user.SetShouldChangePasswordOnNextLogin(false);
                await sessions.RevokeAsync(user.Id, ct: ct);
                change = "PasswordChanged";
                reason = "Success";
            }
        }
        var invalid = reason == "BadPassword";
        if (user != null && (invalid || reason == "Success"))
        {
            var storeLockout = (IUserLockoutStore<User>)store;
            var attempts = new LoginAttempts(user.AccessFailedCount);
            var next = invalid ? attempts.Failed(time.GetUtcNow()) : attempts.Succeeded();
            if (next.Count == 0)
                await storeLockout.ResetAccessFailedCountAsync(user, ct);
            else
                await storeLockout.IncrementAccessFailedCountAsync(user, ct);

            if (next.LockedUntil != null)
            {
                await storeLockout.SetLockoutEnabledAsync(user, true, ct);
                await storeLockout.SetLockoutEndDateAsync(user, next.LockedUntil, ct);
                change = "AccountLocked";
            }
            if (reason == "Success")
                user.SetProperty("LastLoginTime", clock.Now);
            (await users.UpdateAsync(user)).CheckErrors();
        }
        return new LoginResult(user, reason, change, invalidPasswordChange);
    }

    private async Task<bool> AcceptsPasswordAsync(User user, string password)
    {
        foreach (var validator in users.PasswordValidators)
            if (!(await validator.ValidateAsync(users, user, password)).Succeeded) return false;
        return true;
    }
}
