using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IScopedRoleAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task<PageResultDto<ScopedRoleDto>> GetAssignmentsAsync(Guid userId, PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task<PageResultDto<ScopedRoleDto>> GetHistoryAsync(Guid userId, PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task GrantAsync(Guid userId, GrantScopedRoleInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Organizations)]
    Task RevokeAsync(Guid userId, Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.IamAccess)]
    Task<MyRoleScopesDto> GetMyScopesAsync(Guid? organizationId, CancellationToken ct = default);
}
