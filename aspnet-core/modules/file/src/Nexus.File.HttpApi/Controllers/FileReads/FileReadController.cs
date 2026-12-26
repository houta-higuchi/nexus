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

    [HttpGet("content")]
    public async Task<FileResult> StreamAsync(Guid fileId, Guid versionId, [FromQuery] bool requireCurrent, CancellationToken ct)
    {
        var content = await ContentAsync(fileId, versionId, requireCurrent, ct);
        Response.ContentLength = content.ContentLength;
        return File(content.GetStream(), "application/octet-stream");
    }
}
