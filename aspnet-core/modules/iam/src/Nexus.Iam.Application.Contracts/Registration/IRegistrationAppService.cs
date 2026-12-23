using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Permissions;
using Nexus.Iam.Applications;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Registration;

public interface IRegistrationAppService : IApplicationService
{
    [OperationPermission(IamPermissions.Applications)]
    Task<List<ApplicationSummaryDto>> GetApplicationsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Applications)]
    Task CreateApplicationAsync(CreateApplicationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Applications)]
    Task UpdateApplicationAsync(string code, UpdateApplicationInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    Task<List<ClientSummaryDto>> GetClientsAsync(int? page, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    Task<ClientSecretDto> CreateClientAsync(CreateClientInput input, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct = default);

    [OperationPermission(IamPermissions.Clients)]
    Task UpdateClientAsync(string id, UpdateClientInput input, CancellationToken ct = default);
}
