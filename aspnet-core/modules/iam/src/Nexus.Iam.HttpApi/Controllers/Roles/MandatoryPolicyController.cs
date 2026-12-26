using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Roles;

[RemoteService(Name = "Iam")]
[Route("api/iam/applications/{application}/modules/{module}/mandatory-policies/{resource}")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken]
public class MandatoryPolicyController : AbpControllerBase, IMandatoryPolicyAppService
{
    private readonly IMandatoryPolicyAppService service;

    public MandatoryPolicyController(IMandatoryPolicyAppService service)
    {
        this.service = service;
    }

    [HttpGet]
    public Task<MandatoryPolicyDto> GetAsync(string application, string module, string resource, CancellationToken ct) =>
        service.GetAsync(application, module, resource, ct);

    [HttpPut]
    public Task UpdateAsync(string application, string module, string resource, [FromBody] UpdateMandatoryPolicyInput input,
        CancellationToken ct) => service.UpdateAsync(application, module, resource, input, ct);
}
