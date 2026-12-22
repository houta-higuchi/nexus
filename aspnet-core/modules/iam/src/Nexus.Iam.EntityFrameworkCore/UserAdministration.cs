using Microsoft.AspNetCore.Identity;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using IdentityRole = Volo.Abp.Identity.IdentityRole;
using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.Guids;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public enum UserResult { Saved, Missing, Invalid, Duplicate, LastAdministrator }

public record UserProfile(string? UserName, string? Name, string? Email, string? PhoneNumber)
{
    public static string? EmailOrNull(Guid id, string email) =>
        email == EmptyEmail(id) ? null : email;

    internal static string EmptyEmail(Guid id) => $"{id:N}@nexus.invalid";
}

public sealed record NewUser(string? UserName, string? Name, string? Email, string? PhoneNumber, string? Password)
    : UserProfile(UserName, Name, Email, PhoneNumber);

public sealed class UserAdministration(AdminAccess authorization, IDbContextProvider<IamDbContext> databases, IdentityUserManager users,
    IGuidGenerator ids, IdentitySecurityLogManager audit, AdministratorGuard guard,
    SessionService sessions, TimeProvider time) : ITransientDependency
{
    public async Task<object> ListAsync(string? userName, int page, int pageSize, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        var db = await databases.GetDbContextAsync();
        var query = db.Set<IdentityUser>().AsNoTracking().Where(u => !u.IsDeleted);
        if (!string.IsNullOrWhiteSpace(userName))
        {
            var filter = userName.Trim().ToUpperInvariant();
            query = query.Where(u => u.NormalizedUserName.Contains(filter));
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(u => u.NormalizedUserName).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new
            {
                u.Id, u.UserName, u.Name, u.Email, u.PhoneNumber, u.IsActive, u.CreationTime,
                u.LastModificationTime, u.ExtraProperties, u.LockoutEnd, u.LockoutEnabled,
                Roles = (from m in db.Set<IdentityUserRole>()
                         join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                         where m.UserId == u.Id orderby r.Name select r.Name).ToArray()
            }).ToListAsync(ct);
        var items = rows.Select(u => new
        {
            u.Id, u.UserName, u.Name, Email = UserProfile.EmailOrNull(u.Id, u.Email), u.PhoneNumber, u.IsActive, u.CreationTime,
            IsLocked = u.LockoutEnabled && u.LockoutEnd > time.GetUtcNow(),
            u.LastModificationTime, LastLoginTime = u.ExtraProperties.GetValueOrDefault("LastLoginTime"), u.Roles
        });
        return new { total, items };
    }

    public async Task<UserResult> SaveAsync(Guid? id, UserProfile input, string? password, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        return await SaveCoreAsync(id, input, password, ct, false);
    }

    public Task<UserResult> SaveOwnAsync(IdentityUser owner, string? name, string? email, string? phone, CancellationToken ct)
    {
        authorization.RequireOwner(owner.Id);
        return SaveCoreAsync(owner.Id, new(owner.UserName, name, email, phone), null, ct, true);
    }

    private async Task<UserResult> SaveCoreAsync(Guid? id, UserProfile input, string? password, CancellationToken ct, bool self)
    {
        var login = input.UserName?.Trim();
        var name = input.Name?.Trim();
        var email = string.IsNullOrWhiteSpace(input.Email) ? null : input.Email.Trim();
        var phone = string.IsNullOrWhiteSpace(input.PhoneNumber) ? null : input.PhoneNumber.Trim();
        if (login is not { Length: > 0 and <= 256 } || name is not { Length: > 0 and <= 64 }
            || (email != null && (email.Length > 256 || !new EmailAddressAttribute().IsValid(email)
                || email.EndsWith("@nexus.invalid", StringComparison.OrdinalIgnoreCase)))
            || (phone != null && (phone.Length > 16 || !new PhoneAttribute().IsValid(phone)))
            || (id == null && (string.IsNullOrWhiteSpace(password) || password.Length is < 15 or > 128)))
            return UserResult.Invalid;

        var db = await databases.GetDbContextAsync();
        var normalizedName = users.NormalizeName(login);
        var normalizedEmail = users.NormalizeEmail(email);
        if (await db.Set<IdentityUser>().AnyAsync(u => !u.IsDeleted && u.Id != id &&
            (u.NormalizedUserName == normalizedName || (email != null && u.NormalizedEmail == normalizedEmail)
                || (phone != null && u.PhoneNumber == phone)), ct)) return UserResult.Duplicate;

        var userId = id ?? ids.Create();
        email ??= UserProfile.EmptyEmail(userId);
        var user = id == null ? new IdentityUser(userId, login, email) : await users.FindByIdAsync(userId.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        user.Name = name;
        if (user.PhoneNumber != phone) user.SetPhoneNumber(phone, false);
        if (user.UserName != login && !(await users.SetUserNameAsync(user, login)).Succeeded)
            return UserResult.Invalid;
        if (user.Email != email && !(await users.SetEmailAsync(user, email)).Succeeded)
            return UserResult.Invalid;
        var result = id == null ? await users.CreateAsync(user, password!) : await users.UpdateAsync(user);
        if (!result.Succeeded) return UserResult.Invalid;
        return self ? await RecordAsync(user, "ProfileUpdated", "SSO")
            : await RecordAsync(user, id == null ? "UserCreated" : "UserUpdated");
    }

    public async Task<bool> ChangeOwnPasswordAsync(IdentityUser user, Guid sid, string? password,
        string? newPassword, CancellationToken ct)
    {
        authorization.RequireOwner(user.Id);
        if (password is not { Length: > 0 and <= 128 } || string.IsNullOrEmpty(newPassword) ||
            newPassword == password || !await users.CheckPasswordAsync(user, password))
            return false;

        foreach (var validator in users.PasswordValidators)
            if (!(await validator.ValidateAsync(users, user, newPassword)).Succeeded) return false;
        if (!(await users.ChangePasswordAsync(user, password, newPassword)).Succeeded) return false;
        await sessions.RevokeAsync(user.Id, exceptSessionId: sid, ct: ct);
        await RecordAsync(user, "PasswordChanged", "SSO");
        return true;
    }

    public async Task<UserResult> UnlockAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        if (user.LockoutEnabled) (await users.SetLockoutEndDateAsync(user, null)).CheckErrors();
        (await users.ResetAccessFailedCountAsync(user)).CheckErrors();
        return await RecordAsync(user, "AccountUnlocked");
    }

    public async Task<UserResult> ResetPasswordAsync(Guid id, string? password, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        if (password is not { Length: >= 15 and <= 128 }) return UserResult.Invalid;
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        if (await users.CheckPasswordAsync(user, password)) return UserResult.Invalid;
        (await users.RemovePasswordAsync(user)).CheckErrors();
        user.SetShouldChangePasswordOnNextLogin(true);
        if (!(await users.AddPasswordAsync(user, password)).Succeeded) return UserResult.Invalid;
        await sessions.RevokeAsync(id, ct: ct);
        return await RecordAsync(user, "PasswordReset");
    }

    public async Task<UserResult> ForceLogoutAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        await sessions.RevokeAsync(id, ct: ct);
        return await RecordAsync(user, "ForceLogout");
    }

    public Task<UserResult> DeleteAsync(Guid id, CancellationToken ct) => UpdateStatusAsync(id, null, ct);

    public Task<UserResult> ChangeStatusAsync(Guid id, bool active, CancellationToken ct) => UpdateStatusAsync(id, active, ct);

    private async Task<UserResult> UpdateStatusAsync(Guid id, bool? active, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Users");
        await guard.LockAsync(ct);
        var user = await users.FindByIdAsync(id.ToString());
        if (user == null || user.IsDeleted) return UserResult.Missing;
        if (active == user.IsActive) return UserResult.Saved;
        if (active != true && !await guard.CanRemoveAsync(id, ct))
            return UserResult.LastAdministrator;

        if (active.HasValue) user.SetIsActive(active.Value);
        var result = active.HasValue ? await users.UpdateAsync(user) : await users.DeleteAsync(user);
        if (!result.Succeeded) return UserResult.Invalid;
        if (active != true) await sessions.RevokeAsync(id, ct: ct);
        return await RecordAsync(user, active switch
        {
            true => "UserEnabled", false => "UserDisabled", null => "UserDeleted"
        });
    }

    private async Task<UserResult> RecordAsync(IdentityUser user, string action, string client = "IAM")
    {
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = action, ClientId = client, UserName = user.UserName
        });
        return UserResult.Saved;
    }
}
