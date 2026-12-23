using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Nexus.Iam.Permissions;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Users;

public class UserAppService : ApplicationService, IUserAppService
{
    private readonly UserAccountManager users;
    private readonly RoleManager roles;
    private readonly IAdminAccess authorization;
    private readonly IUserDirectoryRepository directory;
    private readonly TimeProvider time;
    private readonly IdentitySecurityLogManager audit;

    public UserAppService(
        UserAccountManager users,
        RoleManager roles,
        IAdminAccess authorization,
        IUserDirectoryRepository directory,
        TimeProvider time,
        IdentitySecurityLogManager audit)
    {
        this.users = users;
        this.roles = roles;
        this.authorization = authorization;
        this.directory = directory;
        this.time = time;
        this.audit = audit;
    }

    public virtual async Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct)
    {
        if (pageSize is < 1 or > 100 || page is < 1 || page > int.MaxValue / (pageSize ?? PageLimits.UserPageSize) || userName?.Length > 256)
            throw new BusinessException(InvalidRequest);
        return await ListAsync(userName, page ?? 1, pageSize ?? PageLimits.UserPageSize, ct);
    }

    public virtual async Task CreateAsync(CreateUserInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.SaveAsync(null, input.UserName, input.Name, input.Email, input.PhoneNumber, input.Password, ct));
    }

    public virtual async Task UpdateAsync(Guid id, UpdateUserInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.SaveAsync(id, input.UserName, input.Name, input.Email, input.PhoneNumber, null, ct));
    }

    public virtual async Task SetActiveAsync(Guid id, SetUserActiveInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.ChangeStatusAsync(id, input.IsActive, ct));
    }

    public virtual async Task UnlockAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.UnlockAsync(id, ct));
    }

    public virtual async Task ResetPasswordAsync(Guid id, ResetUserPasswordInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.ResetPasswordAsync(id, input.Password, ct));
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.DeleteAsync(id, ct));
    }

    public virtual async Task ForceLogoutAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        await CompleteAsync(await users.ForceLogoutAsync(id, ct));
    }

    public virtual async Task AssignRolesAsync(Guid id, AssignUserRolesInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users, IamPermissions.Roles);
        var change = await roles.AssignAsync(id, input.Roles, ct);
        change.Result.ThrowIfFailed();
        if (change.Action != null)
            await audit.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = "Nexus", ClientId = "IAM", Action = change.Action,
                ExtraProperties = { ["TargetUserId"] = id, ["Before"] = change.Before, ["After"] = change.After }
            });
    }

    private static DateTime? LastLogin(object? value) => value switch
    {
        DateTime timestamp => timestamp,
        System.Text.Json.JsonElement { ValueKind: System.Text.Json.JsonValueKind.String } json
            when json.TryGetDateTime(out var parsed) => parsed,
        string text when DateTime.TryParse(text, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var parsed) => parsed,
        _ => null
    };

    private async Task<PageResultDto<UserSummaryDto>> ListAsync(string? userName, int page, int pageSize, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, IamPermissions.Users);
        var (total, rows) = await directory.ListAsync(userName, page, pageSize, ct);
        var items = rows.Select(u => new UserSummaryDto(u.Id, u.UserName, u.Name,
            UserEmail.EmailOrNull(u.Id, u.Email), u.PhoneNumber, u.IsActive, u.CreationTime,
            u.LockoutEnabled && u.LockoutEnd > time.GetUtcNow(), u.LastModificationTime,
            LastLogin(u.ExtraProperties.GetValueOrDefault("LastLoginTime")), u.Roles)).ToArray();
        return new(total, items);
    }

    private async Task CompleteAsync(UserChange change)
    {
        change.Result.ThrowIfFailed();
        if (change.Action != null)
            await audit.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = "Nexus", Action = change.Action, ClientId = "IAM", UserName = change.UserName
            });
    }
}
