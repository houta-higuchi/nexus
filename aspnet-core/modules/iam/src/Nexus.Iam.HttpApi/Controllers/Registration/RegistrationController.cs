using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Applications;
using Nexus.Iam.Permissions;
using Nexus.Iam.Registration;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Registration;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Authenticated exclusively by Bearer. The browser-facing BFF checks CSRF.
public class RegistrationController : AbpControllerBase, IRegistrationAppService
{
    private readonly IRegistrationAppService service;

    public RegistrationController(IRegistrationAppService service)
    {
        this.service = service;
    }

    [HttpGet("applications")]
    [IamPermission(IamPermissions.Applications)]
    public Task<List<ApplicationSummaryDto>> GetApplicationsAsync(int? page, CancellationToken ct) =>
        service.GetApplicationsAsync(page, ct);

    [HttpPost("applications")]
    [IamPermission(IamPermissions.Applications)]
    public Task CreateApplicationAsync([FromBody] CreateApplicationInput input, CancellationToken ct) =>
        service.CreateApplicationAsync(input, ct);

    [HttpPut("applications/{code}")]
    [IamPermission(IamPermissions.Applications)]
    public Task UpdateApplicationAsync(string code, [FromBody] UpdateApplicationInput input, CancellationToken ct) =>
        service.UpdateApplicationAsync(code, input, ct);

    [HttpGet("clients")]
    [IamPermission(IamPermissions.Clients)]
    public Task<List<ClientSummaryDto>> GetClientsAsync(int? page, CancellationToken ct) =>
        service.GetClientsAsync(page, ct);

    [HttpPost("clients")]
    [IamPermission(IamPermissions.Clients)]
    public Task<ClientSecretDto> CreateClientAsync([FromBody] CreateClientInput input, CancellationToken ct) =>
        service.CreateClientAsync(input, ct);

    [HttpPost("clients/{id}/rotate")]
    [IamPermission(IamPermissions.Clients)]
    public Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct) =>
        service.RotateAsync(id, ct);

    [HttpPut("clients/{id}")]
    [IamPermission(IamPermissions.Clients)]
    public Task UpdateClientAsync(string id, [FromBody] UpdateClientInput input, CancellationToken ct) =>
        service.UpdateClientAsync(id, input, ct);
}
