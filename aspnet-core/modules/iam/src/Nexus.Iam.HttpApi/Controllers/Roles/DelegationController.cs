using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Roles;

[RemoteService(Name = "Iam")]
[Route("api/iam/delegations")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken]
public class DelegationController : AbpControllerBase, IDelegationAppService
{
    private readonly IDelegationAppService service;

    public DelegationController(IDelegationAppService service)
    {
        this.service = service;
    }

    [HttpGet("policies")]
    public Task<List<DelegationPolicyDto>> GetPoliciesAsync(int? page, CancellationToken ct) =>
        service.GetPoliciesAsync(page, ct);

    [HttpGet("{id:guid}")]
    public Task<DelegationDto> GetAsync(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpPut("{id:guid}")]
    public Task SetAsync(Guid id, [FromBody] SetDelegationInput input, CancellationToken ct) =>
        service.SetAsync(id, input, ct);
}
