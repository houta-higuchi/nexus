using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using Volo.Abp.Security.Claims;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
using User = Volo.Abp.Identity.IdentityUser;

namespace Nexus.Iam;

public enum LoginOutcome { Success, Challenge, AccessDenied, InvalidCredentials }

public sealed record LoginChallenge(string Step, bool Invalid = false);

public sealed class LoginService(IdentityUserManager users, IUserStore<User> store, TimeProvider time, IOpenIddictApplicationManager clients,
    IDbContextProvider<IamDbContext> databases, AdminAccess permissions,
    ICurrentPrincipalAccessor principal, SessionService sessions, IdentitySecurityLogManager audit, IClock clock) : ITransientDependency
{
    public async Task<BusinessApplication?> ResolveAsync(string id, string callback, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(callback)) return null;
        var client = await clients.FindByClientIdAsync(id, ct);
        if (client == null || !(await clients.GetRedirectUrisAsync(client, ct)).Contains(callback, StringComparer.Ordinal))
            return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        if (!properties.TryGetValue("application", out var code)) return null;
        var target = await (await databases.GetDbContextAsync()).Applications.FindAsync([code.GetString()], ct);
        return target != null && properties.TryGetValue("enabled", out var enabled) && !enabled.GetBoolean()
            ? target with { Enabled = false } : target;
    }

    public async Task<bool> ClientEnabledAsync(string? id, string application, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(id) || await clients.FindByClientIdAsync(id, ct) is not { } client)
            return false;
        var properties = await clients.GetPropertiesAsync(client, ct);
        return properties.TryGetValue("application", out var code) && code.GetString() == application
            && (!properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean());
    }

    private bool IsLocked(User user) => user.LockoutEnabled && user.LockoutEnd > time.GetUtcNow();

    private async Task<bool> HasAccessAsync(User user, string? code, CancellationToken ct)
    {
        if (!user.IsActive || IsLocked(user) || user.ShouldChangePasswordOnNextLogin) return false;
        return await CanEnterAsync(user, code, ct);
    }

    private async Task<bool> CanEnterAsync(User user, string? code, CancellationToken ct)
    {
        if (code == null) return true;
        if ((await (await databases.GetDbContextAsync()).Applications.FindAsync([code], ct))?.Enabled != true) return false;
        return (await GetPermissionsAsync(user, code, ct)).Contains(code + ".Access");
    }

    public Task<HashSet<string>> GetPermissionsAsync(User user, string code, CancellationToken ct) =>
        permissions.PermissionsAsync(user.Id, code, ct);

    public async Task<(User? User, LoginOutcome Outcome, LoginChallenge? Challenge)> LoginAsync(
        string name, string password, string? code, string? newPassword, CancellationToken ct)
    {
        // Serialize attempts across replicas before reading the user's failure count.
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(9, hashtext({users.NormalizeName(name)}))", ct);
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
        LoginChallenge? challenge = null;
        if (reason == "AdditionalSteps" && user != null)
        {
            if (newPassword == null || newPassword == password || !await AcceptsPasswordAsync(user, newPassword))
                challenge = new("password", Invalid: newPassword != null);
            else
            {
                (await users.ChangePasswordAsync(user, password, newPassword)).CheckErrors();
                user.SetShouldChangePasswordOnNextLogin(false);
                await sessions.RevokeAsync(user.Id, ct: ct);
                await audit.SaveAsync(new IdentitySecurityLogContext
                    { Identity = "Nexus", Action = "PasswordChanged", UserName = name, ClientId = code });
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
                await audit.SaveAsync(new IdentitySecurityLogContext
                    { Identity = "Nexus", Action = "AccountLocked", UserName = name, ClientId = code });
            }
            if (reason == "Success")
                user.SetProperty("LastLoginTime", clock.Now);
            (await users.UpdateAsync(user)).CheckErrors();
        }
        await RecordLoginAsync(user, name, reason, code);
        return (user, reason switch
        {
            "Success" => LoginOutcome.Success,
            "AdditionalSteps" => LoginOutcome.Challenge,
            "AccessDenied" => LoginOutcome.AccessDenied,
            _ => LoginOutcome.InvalidCredentials
        }, challenge);
    }

    private async Task RecordLoginAsync(User? user, string name, string action, string? application)
    {
        // Bind the attempted account only for the log write. Never use a caller's cookie as the owner.
        var identity = new ClaimsIdentity();
        if (user != null) identity.AddClaim(new Claim(AbpClaimTypes.UserId, user.Id.ToString()));
        using var subject = principal.Change(new ClaimsPrincipal(identity));
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = action, UserName = user?.UserName ?? name, ClientId = application
        });
    }

    private async Task<bool> AcceptsPasswordAsync(User user, string password)
    {
        foreach (var validator in users.PasswordValidators)
            if (!(await validator.ValidateAsync(users, user, password)).Succeeded) return false;
        return true;
    }

    public async Task<User?> FindAuthorizedAsync(string subject, string? code, CancellationToken ct, bool clientEnabled = true)
    {
        var user = await users.FindByIdAsync(subject);
        if (user == null) return null;
        if (clientEnabled && await HasAccessAsync(user, code, ct)) return user;
        if (code != null) await RecordLoginAsync(user, user.UserName, "AccessDenied", code);
        return null;
    }
}
