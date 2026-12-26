using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Explanations;

public interface IExplanationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Audit)]
    Task<ExplanationDto> ExplainAsync(ExplainPermissionInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Audit)]
    Task<ExplanationDto> InspectAsync(ExplainPermissionInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Audit)]
    Task<SimulationDto> SimulateAsync(SimulationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Audit)]
    Task<SimulationDto> PreviewAsync(SimulationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Users, IamPermissions.Roles, IamPermissions.Audit)]
    Task CommitAsync(CommitSimulationInput input, CancellationToken ct = default);
}
