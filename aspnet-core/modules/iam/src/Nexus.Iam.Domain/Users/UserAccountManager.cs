using Microsoft.AspNetCore.Identity;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.Guids;
using Volo.Abp.Domain.Services;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public sealed class UserChange
{
    private readonly UserResult _result;
    private readonly string? _userName;
    private readonly string? _action;

    public UserChange(UserResult result, string? userName = null, string? action = null)
    {
        _result = result;
        _userName = userName;
        _action = action;
    }

    public UserResult Result
    {
        get { return _result; }
    }

    public string? UserName
    {
        get { return _userName; }
    }

    public string? Action
    {
        get { return _action; }
    }
}

public class UserAccountManager : DomainService
{
    private readonly IUserDirectoryRepository directory;
    private readonly IdentityUserManager users;
    private readonly IGuidGenerator ids;
    private readonly AdministratorGuard guard;
    private readonly SessionRevocation sessions;

    public UserAccountManager(
        IUserDirectoryRepository directory,
        IdentityUserManager users,
        IGuidGenerator ids,
        AdministratorGuard guard,
        SessionRevocation sessions)
    {
        this.directory = directory;
        this.users = users;
        this.ids = ids;
        this.guard = guard;
        this.sessions = sessions;
    }

    public async Task<UserChange> SaveAsync(Guid? id, string? userName, string? displayName, string? contactEmail,
        string? contactPhone, string? password, CancellationToken ct)
    {
        var login = userName?.Trim();
        var name = displayName?.Trim();
        var email = string.IsNullOrWhiteSpace(contactEmail) ? null : contactEmail.Trim();
        var phone = string.IsNullOrWhiteSpace(contactPhone) ? null : contactPhone.Trim();
        if (login is not { Length: > 0 and <= 256 } || name is not { Length: > 0 and <= 64 }
            || (email != null && (email.Length > 256 || !new EmailAddressAttribute().IsValid(email)
                || email.EndsWith("@nexus.invalid", StringComparison.OrdinalIgnoreCase)))
            || (phone != null && (phone.Length > 16 || !new PhoneAttribute().IsValid(phone)))
            || (id == null && (string.IsNullOrWhiteSpace(password) || password.Length is < IamLimits.MinPassword or > IamLimits.MaxPassword)))
            return new UserChange(UserResult.Invalid);

        var normalizedName = users.NormalizeName(login);
        var normalizedEmail = users.NormalizeEmail(email);
        if (await directory.HasDuplicateAsync(id, normalizedName, normalizedEmail, phone, ct)) return new UserChange(UserResult.Duplicate);

        var userId = id ?? ids.Create();
        email ??= UserEmail.EmptyEmail(userId);
        var user = id == null ? new IdentityUser(userId, login, email) : await users.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted) return new UserChange(UserResult.Missing);
        user.Name = name;
        if (user.PhoneNumber != phone) user.SetPhoneNumber(phone, false);
        if (user.UserName != login && !(await users.SetUserNameAsync(user, login)).Succeeded)
            return new UserChange(UserResult.Invalid);
        if (user.Email != email && !(await users.SetEmailAsync(user, email)).Succeeded)
            return new UserChange(UserResult.Invalid);
        var result = id == null ? await users.CreateAsync(user, password!) : await users.UpdateAsync(user);
        if (!result.Succeeded) return new UserChange(UserResult.Invalid);
        return new UserChange(UserResult.Saved, user.UserName, id == null ? "UserCreated" : "UserUpdated");
    }

    public async Task<bool> ChangeOwnPasswordAsync(IdentityUser user, Guid sid, string? password,
        string? newPassword, CancellationToken ct)
    {
        if (password is not { Length: > 0 and <= 128 } || string.IsNullOrEmpty(newPassword) ||
            newPassword == password || !await users.CheckPasswordAsync(user, password))
            return false;

        foreach (var validator in users.PasswordValidators)
            if (!(await validator.ValidateAsync(users, user, newPassword)).Succeeded) return false;
        if (!(await users.ChangePasswordAsync(user, password, newPassword)).Succeeded) return false;
        await sessions.RevokeAsync(user.Id, exceptSessionId: sid, ct: ct);
        return true;
    }

    public async Task<UserChange> UnlockAsync(Guid id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return new UserChange(UserResult.Missing);
        if (user.LockoutEnabled) (await users.SetLockoutEndDateAsync(user, null)).CheckErrors();
        (await users.ResetAccessFailedCountAsync(user)).CheckErrors();
        return new UserChange(UserResult.Saved, user.UserName, "AccountUnlocked");
    }

    public async Task<UserChange> ResetPasswordAsync(Guid id, string? password, CancellationToken ct)
    {
        if (password is not { Length: >= IamLimits.MinPassword and <= IamLimits.MaxPassword }) return new UserChange(UserResult.Invalid);
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return new UserChange(UserResult.Missing);
        if (await users.CheckPasswordAsync(user, password)) return new UserChange(UserResult.Invalid);
        (await users.RemovePasswordAsync(user)).CheckErrors();
        user.SetShouldChangePasswordOnNextLogin(true);
        if (!(await users.AddPasswordAsync(user, password)).Succeeded) return new UserChange(UserResult.Invalid);
        await sessions.RevokeAsync(id, ct: ct);
        return new UserChange(UserResult.Saved, user.UserName, "PasswordReset");
    }

    public async Task<UserChange> ForceLogoutAsync(Guid id, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return new UserChange(UserResult.Missing);
        await sessions.RevokeAsync(id, ct: ct);
        return new UserChange(UserResult.Saved, user.UserName, "ForceLogout");
    }

    public Task<UserChange> DeleteAsync(Guid id, CancellationToken ct) => UpdateStatusAsync(id, null, ct);

    public Task<UserChange> ChangeStatusAsync(Guid id, bool active, CancellationToken ct) => UpdateStatusAsync(id, active, ct);

    private async Task<UserChange> UpdateStatusAsync(Guid id, bool? active, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return new UserChange(UserResult.Missing);
        if (active == user.IsActive) return new UserChange(UserResult.Saved);
        if (active != true && !await guard.CanRemoveAsync(id, ct))
            return new UserChange(UserResult.LastAdministrator);

        if (active.HasValue) user.SetIsActive(active.Value);
        var result = active.HasValue ? await users.UpdateAsync(user) : await users.DeleteAsync(user);
        if (!result.Succeeded) return new UserChange(UserResult.Invalid);
        if (active != true) await sessions.RevokeAsync(id, ct: ct);
        return new UserChange(UserResult.Saved, user.UserName, active switch
        {
            true => "UserEnabled", false => "UserDisabled", null => "UserDeleted"
        });
    }
}
