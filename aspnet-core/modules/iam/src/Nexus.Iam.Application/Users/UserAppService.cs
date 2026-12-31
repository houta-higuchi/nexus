using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Auditing;
using Nexus.Iam.Organizations;
using Volo.Abp.Authorization;
using Volo.Abp.MultiTenancy;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Users;

public class UserAppService : ApplicationService, IUserAppService
{
    private readonly AdministratorGuard guard;
    private readonly DelegationAccess delegation;
    private readonly UserAccountManager users;
    private readonly ICurrentUser actor;
    private readonly RoleManager roles;
    private readonly AdminAccess authorization;
    private readonly ICurrentTenant tenant;
    private readonly IOrganizationRepository organizations;
    private readonly IUserDirectoryRepository directory;
    private readonly TimeProvider time;
    private readonly IdentitySecurityLogManager audit;

    public UserAppService(
        AdministratorGuard guard,
        DelegationAccess delegation,
        UserAccountManager users,
        ICurrentUser actor,
        RoleManager roles,
        AdminAccess authorization,
        ICurrentTenant tenant,
        IOrganizationRepository organizations,
        IUserDirectoryRepository directory,
        TimeProvider time,
        IdentitySecurityLogManager audit)
    {
        this.guard = guard;
        this.delegation = delegation;
        this.users = users;
        this.actor = actor;
        this.roles = roles;
        this.authorization = authorization;
        this.tenant = tenant;
        this.organizations = organizations;
        this.directory = directory;
        this.time = time;
        this.audit = audit;
    }

    public virtual async Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct)
    {
        if (userName?.Length > 256)
            throw new BusinessException(InvalidRequest);
        var (number, size) = PageLimits.Users(page, pageSize);
        var rows = await authorization.RequireRowsAsync<IUserAppService>(ct);
        return await ListAsync(userName, number, size, ct, rows);
    }

    public virtual async Task<UserSummaryDto> GetAsync(Guid id, CancellationToken ct)
    {
        var rows = await authorization.RequireRowsAsync<IUserAppService>(ct, id)
            ?? throw new AbpAuthorizationException();
        var result = await ListAsync(null, 1, 1, ct, rows, id);
        return result.Items.SingleOrDefault() ?? throw new BusinessException(Missing);
    }

    public virtual async Task CreateAsync(CreateUserInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await CompleteAsync(await users.SaveAsync(null, input.UserName, input.Name, input.Email, input.PhoneNumber, input.Password, ct));
    }

    public virtual async Task UpdateAsync(Guid id, UpdateUserInput input, CancellationToken ct)
    {
        var rows = await authorization.RequireRowsAsync<IUserAppService>(ct, id);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        var fields = input.SubmittedFields();
        if (rows != null)
        {
            var organization = (await organizations.GetMembershipAsync(id, ct)).PrimaryId ?? Guid.Empty;
            var visible = rows.Predicate(actor.GetId(), tenant.Id, ("User", "Read", "Visibility"));
            if (!visible.Compile(preferInterpretation: true)(organization, id)) throw new BusinessException(Missing);
            try
            {
                rows.RequireChange(actor.GetId(), tenant.Id, "User", "Edit", organization, id, organization, id, fields);
            }
            catch (AbpAuthorizationException)
            {
                await authorization.RecordDenialAsync("UserFieldWriteDenied", id.ToString());
                throw;
            }
        }
        await CompleteAsync(await users.SaveAsync(id, input.UserName, input.Name, input.Email, input.PhoneNumber, null, ct, fields));
    }

    public virtual async Task SetActiveAsync(Guid id, SetUserActiveInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        await CompleteAsync(await users.ChangeStatusAsync(id, input.IsActive, ct));
    }

    public virtual async Task UnlockAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        await CompleteAsync(await users.UnlockAsync(id, ct));
    }

    public virtual async Task ResetPasswordAsync(Guid id, ResetUserPasswordInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        await CompleteAsync(await users.ResetPasswordAsync(id, input.Password, ct));
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        await CompleteAsync(await users.DeleteAsync(id, ct));
    }

    public virtual async Task ForceLogoutAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct, id);
        await guard.LockAsync(ct);
        await delegation.UserAsync(id, ct);
        await CompleteAsync(await users.ForceLogoutAsync(id, ct));
    }

    public virtual async Task AssignRolesAsync(Guid id, AssignUserRolesInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IUserAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.RequireGlobalAssignmentAsync(id, input.Roles, ct);
        var change = await roles.AssignAsync(actor.GetId(), id, input.Roles, ct);
        change.Result.ThrowIfFailed();
        if (change.Action != null)
            await audit.SaveAsync(new AdminSecurityLogContext
            {
                ClientId = "IAM", Action = change.Action,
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

    private async Task<PageResultDto<UserSummaryDto>> ListAsync(string? userName, int page, int pageSize,
        CancellationToken ct, RowAuthorization? plan, Guid? id = null)
    {
        var scope = await delegation.CurrentAsync(ct);
        var use = ("User", "Read", id.HasValue ? "Detail" : "List");
        var filtering = !string.IsNullOrWhiteSpace(userName);
        var predicate = plan?.Predicate(actor.GetId(), tenant.Id, use, filtering ? "userName" : null);
        var (total, rows) = await directory.ListAsync(userName, page, pageSize, ct, scope?.UserIds, id, predicate);
        var platform = scope == null && await delegation.IsPlatformAsync(ct);
        var items = rows.Select(u =>
        {
            if (filtering && plan != null && !plan.CanQuery(actor.GetId(), tenant.Id, use, u.PrimaryId, u.Id, "userName", "filter"))
                throw new AbpAuthorizationException();
            var values = new Dictionary<string, object?> { ["userName"] = u.UserName, ["name"] = u.Name,
                ["email"] = UserEmail.EmailOrNull(u.Id, u.Email), ["phoneNumber"] = u.PhoneNumber,
                ["isActive"] = u.IsActive, ["creationTime"] = u.CreationTime.ToString("O"),
                ["isLocked"] = u.LockoutEnabled && u.LockoutEnd > time.GetUtcNow(),
                ["lastModificationTime"] = u.LastModificationTime?.ToString("O"),
                ["lastLoginTime"] = LastLogin(u.ExtraProperties.GetValueOrDefault("LastLoginTime"))?.ToString("O") };
            // Project a scalar marker. A role list is never passed to the scalar field projector.
            if (scope == null || plan == null) values["roles"] = true;
            var projection = plan?.Project(actor.GetId(), tenant.Id, use, u.PrimaryId, u.Id, values);
            var fields = projection?.Fields ?? values;
            if (!fields.ContainsKey("name")) throw new AbpAuthorizationException();
            var hints = plan?.Describe(actor.GetId(), tenant.Id, use, u.PrimaryId, u.Id,
                ["name", "email", "phoneNumber"], "IAM.User.Update");
            JsonElement Field(string key) => fields.TryGetValue(key, out var value)
                ? JsonSerializer.SerializeToElement(value) : default;
            return new UserSummaryDto(u.Id, (string?)fields.GetValueOrDefault("userName"), (string?)fields["name"],
                Field("email"), Field("phoneNumber"), Field("isActive"), Field("creationTime"),
                Field("isLocked"), Field("lastModificationTime"), Field("lastLoginTime"),
                fields.GetValueOrDefault("roles") is true ? JsonSerializer.SerializeToElement(scope == null ? u.Roles : []) : default,
                platform && !u.Roles.Contains(AdministratorGuard.Role), scope != null,
                hints?.Writable, hints?.Masked, projection?.Actions);
        }).ToArray();
        return new(total, items);
    }

    private async Task CompleteAsync(UserChange change)
    {
        change.Result.ThrowIfFailed();
        if (change.Action != null)
            await audit.SaveAsync(new AdminSecurityLogContext
            {
                Action = change.Action, ClientId = "IAM", UserName = change.UserName
            });
    }
}
