using Nexus.Application.Contracts.Authorization;
using Nexus.Application.Contracts.Pagination;
using Nexus.Iam.Permissions;
using Nexus.Iam.Registration;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Machines;

public interface IMachineAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Roles, IamPermissions.Clients)]
    Task<PageResultDto<MachineRoleDto>> GetRolesAsync(PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles, IamPermissions.Clients)]
    Task<PageResultDto<MachineDto>> GetListAsync(PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles, IamPermissions.Clients)]
    Task<ClientSecretDto> CreateAsync(CreateMachineInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Roles, IamPermissions.Clients)]
    Task UpdateAsync(Guid id, UpdateMachineInput input, CancellationToken ct = default);
}
