using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Organizations;

public interface IOrganizationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Organizations)]
    Task<List<OrganizationDto>> GetListAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations)]
    Task CreateAsync(CreateOrganizationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations)]
    Task MoveAsync(Guid id, MoveOrganizationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations)]
    Task DisableAsync(Guid id, DisableOrganizationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users)]
    Task<MembershipDto> GetMembershipAsync(Guid userId, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users)]
    Task SetMembershipAsync(Guid userId, SetMembershipInput input, CancellationToken ct = default);
}
