using Microsoft.AspNetCore.Mvc;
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
    [IamPermission("IAM.Applications")]
    public Task<List<ApplicationInput>> GetApplicationsAsync(int? page, CancellationToken ct) =>
        service.GetApplicationsAsync(page, ct);

    [HttpPost("applications")]
    [IamPermission("IAM.Applications")]
    public Task CreateApplicationAsync([FromBody] ApplicationInput input, CancellationToken ct) =>
        service.CreateApplicationAsync(input, ct);

    [HttpPut("applications/{code}")]
    [IamPermission("IAM.Applications")]
    public Task UpdateApplicationAsync(string code, [FromBody] ApplicationInput input, CancellationToken ct) =>
        service.UpdateApplicationAsync(code, input, ct);

    [HttpGet("clients")]
    [IamPermission("IAM.Clients")]
    public Task<List<ClientInput>> GetClientsAsync(int? page, CancellationToken ct) =>
        service.GetClientsAsync(page, ct);

    [HttpPost("clients")]
    [IamPermission("IAM.Clients")]
    public Task<ClientSecretDto> CreateClientAsync([FromBody] ClientInput input, CancellationToken ct) =>
        service.CreateClientAsync(input, ct);

    [HttpPost("clients/{id}/rotate")]
    [IamPermission("IAM.Clients")]
    public Task<ClientSecretDto> RotateAsync(string id, CancellationToken ct) =>
        service.RotateAsync(id, ct);

    [HttpPut("clients/{id}")]
    [IamPermission("IAM.Clients")]
    public Task UpdateClientAsync(string id, [FromBody] ClientInput input, CancellationToken ct) =>
        service.UpdateClientAsync(id, input, ct);
}
