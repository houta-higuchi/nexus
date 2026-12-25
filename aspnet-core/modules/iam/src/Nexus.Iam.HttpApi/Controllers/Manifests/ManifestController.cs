using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Manifests;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Nexus.Iam.HttpApi.Manifests;

[RemoteService(Name = "Iam")]
[IgnoreAntiforgeryToken]
public class ManifestController : AbpControllerBase, IManifestAppService
{
    private readonly IManifestAppService _service;

    public ManifestController(IManifestAppService service)
    {
        _service = service;
    }

    [HttpPut("authorization/v1/applications/{application}/modules/{module}/manifest")]
    [TypeFilter(typeof(ManifestFilter), Order = int.MinValue)]
    [DisableAuditing]
    [RequestSizeLimit(1024 * 1024)]
    public Task<RevisionDto> PublishAsync(string application, string module, [FromBody] PublishManifestInput? input,
        [FromHeader(Name = "Authorization")] string? authorization, CancellationToken ct) =>
        _service.PublishAsync(application, module, input, authorization, ct);

    [HttpGet("api/iam/applications/{application}/modules/{module}/manifest")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    public Task<ManifestCatalogDto> GetAsync(string application, string module, string? code, CancellationToken ct) =>
        _service.GetAsync(application, module, code, ct);
}
