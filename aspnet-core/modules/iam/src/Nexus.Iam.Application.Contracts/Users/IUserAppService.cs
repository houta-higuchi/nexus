using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

public interface IUserAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.List", "用户列表", "IAM.User.List")]
    [ResourceUse("User", "Read", "List", new[] { "userName", "name", "email", "phoneNumber",
        "isActive", "isLocked", "creationTime", "lastModificationTime", "lastLoginTime", "roles" }, "User.View",
        FilterFields = new[] { "userName" }, PreviewOperations = new[] { "IAM.User.Get", "IAM.User.Update" })]
    Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.Get", "用户详情", "IAM.User.Get")]
    [ResourceUse("User", "Read", "Detail", new[] { "userName", "name", "email", "phoneNumber",
        "isActive", "isLocked", "creationTime", "lastModificationTime", "lastLoginTime", "roles" }, "User.View",
        PreviewOperations = new[] { "IAM.User.Update" })]
    Task<UserSummaryDto> GetAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.Create", "新增用户", "IAM.User.Create")]
    Task CreateAsync(CreateUserInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.Update", "更新用户资料", "IAM.User.Update")]
    [ResourceUse("User", "Read", "Visibility", new string[0], "User.Edit")]
    [ResourceUse("User", "Edit", "Save", new string[0], "User.Edit",
        WriteFields = new[] { "name", "email", "phoneNumber" })]
    Task UpdateAsync(Guid id, UpdateUserInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.SetActive", "启停用户", "IAM.User.SetActive")]
    Task SetActiveAsync(Guid id, SetUserActiveInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.Unlock", "解锁用户", "IAM.User.Unlock")]
    Task UnlockAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.ResetPassword", "用户重置密码", "IAM.User.ResetPassword")]
    Task ResetPasswordAsync(Guid id, ResetUserPasswordInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    [PermissionApi("IAM.User.Delete", "删除用户", "IAM.User.Delete")]
    Task DeleteAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, DeniedAction = "ForceLogoutDenied")]
    [PermissionApi("IAM.User.ForceLogout", "用户强制登出", "IAM.User.ForceLogout")]
    Task ForceLogoutAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles)]
    [PermissionApi("IAM.User.AssignRoles", "分配用户角色", "IAM.User.AssignRoles")]
    Task AssignRolesAsync(Guid id, AssignUserRolesInput input, CancellationToken ct = default);
}
