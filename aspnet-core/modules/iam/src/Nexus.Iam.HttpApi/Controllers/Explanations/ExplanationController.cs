using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Explanations;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Auditing;

namespace Nexus.Iam.HttpApi.Explanations;

[RemoteService(Name = "Iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken]
[DisableAuditing]
[RequestSizeLimit(8192)]
public class ExplanationController : AbpControllerBase, IExplanationAppService
{
    private readonly IExplanationAppService service;

    public ExplanationController(IExplanationAppService service)
    {
        this.service = service;
    }

    [HttpPost("authorization/v1/explanations")]
    public Task<ExplanationDto> ExplainAsync([FromBody] ExplainPermissionInput input, CancellationToken ct) =>
        service.ExplainAsync(input, ct);

    [HttpPost("api/iam/explanations")]
    public Task<ExplanationDto> InspectAsync([FromBody] ExplainPermissionInput input, CancellationToken ct) =>
        service.InspectAsync(input, ct);

    [HttpPost("authorization/v1/simulations")]
    [RequestSizeLimit(65536)]
    public Task<SimulationDto> SimulateAsync([FromBody] SimulationInput input, CancellationToken ct) =>
        service.SimulateAsync(input, ct);

    [HttpPost("api/iam/simulations")]
    [RequestSizeLimit(65536)]
    public Task<SimulationDto> PreviewAsync([FromBody] SimulationInput input, CancellationToken ct) =>
        service.PreviewAsync(input, ct);

    [HttpPost("api/iam/simulations/commit")]
    [RequestSizeLimit(65536)]
    public Task CommitAsync([FromBody] CommitSimulationInput input, CancellationToken ct) =>
        service.CommitAsync(input, ct);
}
