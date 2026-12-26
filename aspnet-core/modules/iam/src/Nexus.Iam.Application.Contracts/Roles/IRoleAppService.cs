using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IRoleAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task<PageResultDto<RoleDetailDto>> GetAssignableAsync(PageInput input, CancellationToken ct = default);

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
    [PermissionApi("IAM.Role.List", "查询角色", "IAM.Role.List")]
    Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    [PermissionApi("IAM.Role.GetPermissions", "角色查询权限选项", "IAM.Role.GetPermissions")]
    Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    [PermissionApi("IAM.Role.Create", "新增角色", "IAM.Role.Create")]
    Task CreateAsync(CreateRoleInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    [PermissionApi("IAM.Role.Update", "修改角色", "IAM.Role.Update")]
    Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles)]
    [PermissionApi("IAM.Role.Delete", "删除角色", "IAM.Role.Delete")]
    Task DeleteAsync(Guid id, CancellationToken ct = default);
}
