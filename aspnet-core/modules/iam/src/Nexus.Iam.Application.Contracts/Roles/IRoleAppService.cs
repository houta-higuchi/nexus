using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IRoleAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task<List<RoleDetailDto>> GetAssignableAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.IamAccess)]
    [PermissionApi("IAM.Role.Get", "角色详情", "IAM.Role.Get")]
    Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task<RoleFeaturesDto> GetFeaturesAsync(Guid id, string application, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task<PermissionOptionsDto> GetOptionsAsync(Guid id, string application, PermissionOptionInput input,
        CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task UpdateFeaturesAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task CreateAsync(CreateRoleInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
