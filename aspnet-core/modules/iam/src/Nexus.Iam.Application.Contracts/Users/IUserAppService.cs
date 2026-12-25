using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Users;

public interface IUserAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users)]
    Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task CreateAsync(CreateUserInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task UpdateAsync(Guid id, UpdateUserInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task SetActiveAsync(Guid id, SetUserActiveInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task UnlockAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task ResetPasswordAsync(Guid id, ResetUserPasswordInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users)]
    Task DeleteAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, DeniedAction = "ForceLogoutDenied")]
    Task ForceLogoutAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles)]
    [PermissionApi("IAM.User.AssignRoles", "分配用户角色", "IAM.User.AssignRoles")]
    Task AssignRolesAsync(Guid id, AssignUserRolesInput input, CancellationToken ct = default);
}
