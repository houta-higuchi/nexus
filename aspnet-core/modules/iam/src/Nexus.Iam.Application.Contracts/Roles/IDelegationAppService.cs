using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Roles;

public interface IDelegationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users, IamPermissions.Roles)]
    Task<PageResultDto<DelegationPolicyDto>> GetPoliciesAsync(PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles)]
    Task<DelegationDto> GetAsync(Guid id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles)]
    Task SetAsync(Guid id, SetDelegationInput input, CancellationToken ct = default);
}
