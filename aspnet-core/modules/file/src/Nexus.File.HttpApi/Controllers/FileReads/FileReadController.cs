using Microsoft.AspNetCore.Mvc;
using Nexus.File.FileReads;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Uow;

namespace Nexus.File.HttpApi.FileReads;

[Route("internal/file/files/{fileId:guid}/versions/{versionId:guid}/qa")]
[TypeFilter<FileReadFilter>]
[RemoteService]
[ApiController]
[UnitOfWork(IsDisabled = true)]
public class FileReadController : ControllerBase, IFileReadAppService
{
    private readonly IFileReadAppService service;

    public FileReadController(IFileReadAppService service)
    {
        this.service = service;
    }

    [HttpPost("~/internal/file/files/{fileId:guid}/versions/{versionId:guid}/preview/lines")]
    [RequestSizeLimit(1024)]
    public Task<PreviewLinesDto> LinesAsync(Guid fileId, Guid versionId, [FromBody] LineRangeInput input, CancellationToken ct) =>
        service.LinesAsync(fileId, versionId, input, ct);

    [HttpGet("~/internal/file/files/{fileId:guid}/qa/current")]
    public Task<FileMetadataDto> CurrentAsync(Guid fileId, CancellationToken ct) =>
        service.CurrentAsync(fileId, ct);

    [NonAction]
    public Task<byte[]> PageAsync(Guid fileId, Guid versionId, PageInput input, CancellationToken ct) =>
        service.PageAsync(fileId, versionId, input, ct);

    [HttpPost("~/internal/file/files/{fileId:guid}/versions/{versionId:guid}/preview/page")]
    [RequestSizeLimit(1024)]
    public async Task<FileResult> RenderAsync(Guid fileId, Guid versionId, [FromBody] PageInput input, CancellationToken ct)
    {
        var image = await PageAsync(fileId, versionId, input, ct);
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(image, "image/png");
    }

    [HttpPost("check")]
    public async Task CheckAsync(Guid fileId, Guid versionId, [FromQuery] bool requireCurrent, CancellationToken ct)
    {
        await service.CheckAsync(fileId, versionId, requireCurrent, ct);
        Response.StatusCode = 204;
    }

    [HttpGet("metadata")]
    public Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, [FromQuery] bool requireCurrent, CancellationToken ct) =>
        service.MetadataAsync(fileId, versionId, requireCurrent, ct);

    [NonAction]
    public Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct) =>
        service.ContentAsync(fileId, versionId, requireCurrent, ct);

    [NonAction]
    public Task<IRemoteStreamContent> DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        service.DownloadAsync(fileId, versionId, ct);

    [HttpGet("~/internal/file/files/{fileId:guid}/versions/{versionId:guid}/download")]
    public async Task<FileResult> AttachmentAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var content = await DownloadAsync(fileId, versionId, ct);
        Response.Headers.ContentDisposition = "attachment; filename*=UTF-8''" + Uri.EscapeDataString(content.FileName!);
        Response.ContentLength = content.ContentLength;
        return File(content.GetStream(), "application/octet-stream");
    }

    [HttpGet("content")]
    public async Task<FileResult> StreamAsync(Guid fileId, Guid versionId, [FromQuery] bool requireCurrent, CancellationToken ct)
    {
        var content = await ContentAsync(fileId, versionId, requireCurrent, ct);
        Response.ContentLength = content.ContentLength;
        return File(content.GetStream(), "application/octet-stream");
    }
}
