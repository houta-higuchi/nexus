using Microsoft.AspNetCore.Mvc;
using Nexus.File.VersionGrants;
using Volo.Abp;

namespace Nexus.File.HttpApi.VersionGrants;

[Route("api/file/files/{fileId:guid}/versions/{versionId:guid}")]
[TypeFilter<FileSessionFilter>]
[TypeFilter<VersionGrantFilter>]
[ApiController]
[RemoteService]
public class VersionGrantController : ControllerBase, IVersionGrantAppService
{
    private readonly IVersionGrantAppService service;

    public VersionGrantController(IVersionGrantAppService service)
    {
        this.service = service;
    }

    [Volo.Abp.Uow.UnitOfWork(IsDisabled = true)]
    [Volo.Abp.Auditing.DisableAuditing]
    [RequestSizeLimit(65536)]
    [HttpPost("~/api/file/assistant-launches")]
    public Task<LaunchReceiptDto> LaunchAsync([FromBody] FileSelectionInput input, CancellationToken ct) =>
        service.LaunchAsync(input, ct);

    [HttpGet("~/api/file/qa/files")]
    public Task<FileChoicesDto> CurrentAsync([FromQuery] string? cursor, CancellationToken ct) =>
        service.CurrentAsync(cursor, ct);

    [HttpGet("~/api/file/files/{fileId:guid}/qa/versions")]
    public Task<FileChoicesDto> VersionsAsync(Guid fileId, [FromQuery] string? cursor, CancellationToken ct) =>
        service.VersionsAsync(fileId, cursor, ct);

    [HttpPost("~/api/file/files/{fileId:guid}/delegate-grants")]
    public Task GrantServiceAsync(Guid fileId, [FromBody] ServiceGrantInput input, CancellationToken ct) =>
        EmptyAsync(service.GrantServiceAsync(fileId, input, ct));

    [HttpDelete("~/api/file/files/{fileId:guid}/delegate-grants/{grantId:guid}")]
    public Task RevokeServiceAsync(Guid fileId, Guid grantId, CancellationToken ct) =>
        EmptyAsync(service.RevokeServiceAsync(fileId, grantId, ct));

    [HttpGet("grants")]
    public Task<VersionGrantListDto> ListAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        service.ListAsync(fileId, versionId, ct);

    [HttpGet("grant-sources")]
    public Task<GrantSourcesDto> SourcesAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        service.SourcesAsync(fileId, versionId, ct);

    [HttpPost("remaining-access")]
    public Task<RemainingAccessDto> RemainingAsync(Guid fileId, Guid versionId, [FromBody] InspectGrantInput input, CancellationToken ct) =>
        service.RemainingAsync(fileId, versionId, input, ct);

    [HttpDelete("~/api/file/files/{fileId:guid}/grants/{grantId:guid}")]
    public Task RevokeAllAsync(Guid fileId, Guid grantId, CancellationToken ct) =>
        EmptyAsync(service.RevokeAllAsync(fileId, grantId, ct));

    [HttpPost("~/api/file/files/{fileId:guid}/grants")]
    public Task GrantAllAsync(Guid fileId, [FromBody] WholeGrantInput input, CancellationToken ct) =>
        EmptyAsync(service.GrantAllAsync(fileId, input, ct));

    [HttpPost("grants")]
    public Task CreateAsync(Guid fileId, Guid versionId, [FromBody] VersionGrantInput input, CancellationToken ct) =>
        EmptyAsync(service.CreateAsync(fileId, versionId, input, ct));

    [HttpDelete("grants/{grantId:guid}")]
    public Task RevokeAsync(Guid fileId, Guid versionId, Guid grantId, CancellationToken ct) =>
        EmptyAsync(service.RevokeAsync(fileId, versionId, grantId, ct));

    [HttpPost("eligibility/preview")]
    public Task PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        EmptyAsync(service.PreviewAsync(fileId, versionId, ct));

    [HttpPost("eligibility/download")]
    public Task DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        EmptyAsync(service.DownloadAsync(fileId, versionId, ct));

    [HttpPost("eligibility/qa")]
    public Task QaAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        EmptyAsync(service.QaAsync(fileId, versionId, ct));

    [HttpPost("eligibility/index")]
    public Task IndexAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        EmptyAsync(service.IndexAsync(fileId, versionId, ct));

    private async Task EmptyAsync(Task operation)
    {
        await operation;
        Response.StatusCode = 204;
    }
}
