using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Nexus.File.Assistant;
using Volo.Abp;
using Volo.Abp.Auditing;
using Volo.Abp.Uow;

namespace Nexus.File.HttpApi.Assistant;

[Route("internal/file")]
[TypeFilter<AssistantFileFilter>]
[RemoteService]
[ApiController]
[DisableAuditing]
[UnitOfWork(IsDisabled = true)]
public class AssistantFileController : ControllerBase, IAssistantFileAppService
{
    private readonly IAssistantFileAppService service;

    public AssistantFileController(IAssistantFileAppService service)
    {
        this.service = service;
    }

    [HttpPost("private-attachments")]
    [RequestSizeLimit(1500000)]
    public Task<AttachmentCreatedDto> AttachmentCreateAsync(CancellationToken ct) =>
        service.AttachmentCreateAsync(ct);

    [HttpPost("private-attachments/{fileId}/versions/{versionId}/check")]
    [RequestSizeLimit(4096)]
    public Task<AssistantFileDto> AttachmentCheckAsync(CancellationToken ct) =>
        service.AttachmentCheckAsync(ct);

    [HttpGet("private-attachments/{fileId}/versions/{versionId}/content")]
    [RequestSizeLimit(4096)]
    public Task<AssistantFileDto> AttachmentContentAsync(CancellationToken ct) =>
        service.AttachmentContentAsync(ct);

    [HttpPost("private-attachments/{fileId}/versions/{versionId}/lines")]
    [RequestSizeLimit(4096)]
    public Task<AttachmentLinesDto> AttachmentLinesAsync([BindNever] AttachmentLinesInput input, CancellationToken ct) =>
        service.AttachmentLinesAsync(input, ct);

    [HttpGet("private-attachments/{fileId}/versions/{versionId}/download")]
    [RequestSizeLimit(4096)]
    public Task<AssistantFileDto> AttachmentOriginalAsync(CancellationToken ct) =>
        service.AttachmentOriginalAsync(ct);

    [HttpPost("statistics-manifests")]
    [RequestSizeLimit(4096)]
    public Task<StatisticsManifestDto> StatisticsFreezeAsync([BindNever] StatisticsFreezeInput input, CancellationToken ct) =>
        service.StatisticsFreezeAsync(input, ct);

    [HttpPost("statistics-manifests/{id}/pages")]
    [RequestSizeLimit(4096)]
    public Task<StatisticsPageDto> StatisticsPageAsync([BindNever] StatisticsPageInput input, CancellationToken ct) =>
        service.StatisticsPageAsync(input, ct);

    [HttpGet("statistics-manifests/{id}/files/{fileId}/versions/{versionId}")]
    [RequestSizeLimit(4096)]
    public Task<AssistantFileDto> StatisticsInputAsync(CancellationToken ct) =>
        service.StatisticsInputAsync(ct);

    [HttpPost("statistics-manifests/{id}/check")]
    [RequestSizeLimit(4096)]
    public Task<AssistantFileDto> StatisticsCheckAsync(CancellationToken ct) =>
        service.StatisticsCheckAsync(ct);
}
