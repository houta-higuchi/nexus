using Nexus.Iam.Applications;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Registration;

public interface IRegistrationAppService : IApplicationService
{
    Task<List<ApplicationSummaryDto>> GetApplicationsAsync(int? page, CancellationToken ct = default);
    Task CreateApplicationAsync(CreateApplicationInput input, CancellationToken ct = default);
    Task UpdateApplicationAsync(string code, UpdateApplicationInput input, CancellationToken ct = default);
    Task<List<ClientSummaryDto>> GetClientsAsync(int? page, CancellationToken ct = default);
    Task<ClientSecretDto> CreateClientAsync(CreateClientInput input, CancellationToken ct = default);
    Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct = default);
    Task UpdateClientAsync(string id, UpdateClientInput input, CancellationToken ct = default);
}
