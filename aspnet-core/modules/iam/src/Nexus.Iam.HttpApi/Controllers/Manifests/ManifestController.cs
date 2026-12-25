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

    [HttpGet("api/iam/applications/{application}/modules/{module}/manifest/history/{revision}")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    public Task<ManifestCatalogDto> GetHistoryAsync(string application, string module, string revision, CancellationToken ct) =>
        _service.GetHistoryAsync(application, module, revision, ct);

    [HttpPost("api/iam/applications/{application}/modules/{module}/manifest/preview")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    [DisableAuditing]
    [RequestSizeLimit(1024 * 1024)]
    public Task<ManifestCatalogDto> PreviewAsync(string application, string module, [FromBody] PublishManifestInput input,
        CancellationToken ct) => _service.PreviewAsync(application, module, input, ct);

    [HttpPut("api/iam/applications/{application}/modules/{module}/manifest/overrides/{code}")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    public Task<RevisionDto> OverrideAsync(string application, string module, string code,
        [FromBody] OverrideManifestInput input, CancellationToken ct) =>
        _service.OverrideAsync(application, module, code, input, ct);

    [HttpPut("api/iam/applications/{application}/modules/{module}/manifest/overrides")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    [RequestSizeLimit(1024 * 1024)]
    public Task<RevisionDto> BatchOverrideAsync(string application, string module, [FromBody] BatchOverrideInput input,
        CancellationToken ct) => _service.BatchOverrideAsync(application, module, input, ct);

    [HttpGet("api/iam/applications/{application}/modules/{module}/manifest/apis")]
    [ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
    public Task<ApiCatalogDto> GetApisAsync(string application, string module, CancellationToken ct) =>
        _service.GetApisAsync(application, module, ct);
}
