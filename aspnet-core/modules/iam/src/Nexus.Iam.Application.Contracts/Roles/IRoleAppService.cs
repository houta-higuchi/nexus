using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IRoleAppService : IApplicationService
{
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
