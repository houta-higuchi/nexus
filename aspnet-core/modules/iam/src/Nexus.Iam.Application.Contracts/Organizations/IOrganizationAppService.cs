using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Organizations;

public interface IOrganizationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Organizations)]
    Task<PageResultDto<OrganizationDto>> GetListAsync(PageInput input, CancellationToken ct = default);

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

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users, IamPermissions.Roles)]
    Task<PageResultDto<PositionDto>> GetPositionsAsync(PageInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users, IamPermissions.Roles)]
    Task CreatePositionAsync(CreatePositionInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users, IamPermissions.Roles)]
    Task SetPositionRolesAsync(Guid id, SetPositionRolesInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users, IamPermissions.Roles)]
    Task DisablePositionAsync(Guid id, DisablePositionInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Organizations, IamPermissions.Users, IamPermissions.Roles)]
    Task TransferAsync(Guid userId, TransferInput input, CancellationToken ct = default);
}
