using Volo.Abp.Application.Services;

namespace Nexus.Iam.Registration;

public interface IRegistrationAppService : IApplicationService
{
    Task<List<ApplicationInput>> GetApplicationsAsync(int? page, CancellationToken ct = default);
    Task CreateApplicationAsync(ApplicationInput input, CancellationToken ct = default);
    Task UpdateApplicationAsync(string code, ApplicationInput input, CancellationToken ct = default);
    Task<List<ClientInput>> GetClientsAsync(int? page, CancellationToken ct = default);
    Task<ClientSecretDto> CreateClientAsync(ClientInput input, CancellationToken ct = default);
    Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct = default);
    Task UpdateClientAsync(string id, ClientInput input, CancellationToken ct = default);
}
