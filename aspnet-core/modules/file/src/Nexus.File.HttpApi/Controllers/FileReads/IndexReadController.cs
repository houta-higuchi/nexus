using Volo.Abp.Content;
using Microsoft.AspNetCore.Mvc;
using Nexus.File.FileReads;
using Volo.Abp;

namespace Nexus.File.HttpApi.FileReads;

[Route("api/file/files/{fileId:guid}/versions/{versionId:guid}/index")]
[TypeFilter<FileSessionFilter>]
[TypeFilter<IndexReadFilter>]
[ApiController]
[RemoteService]
public class IndexReadController : ControllerBase, IIndexReadAppService
{
    private readonly IIndexReadAppService service;

    public IndexReadController(IIndexReadAppService service)
    {
        this.service = service;
    }

    [HttpGet("metadata")]
    public Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        service.MetadataAsync(fileId, versionId, ct);

    [NonAction]
    public Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        service.ContentAsync(fileId, versionId, ct);

    [HttpGet("content")]
    [ActionName("Content")]
    public async Task<FileResult> StreamAsync(Guid fileId, Guid versionId, CancellationToken ct)
    {
        var content = await ContentAsync(fileId, versionId, ct);
        Response.ContentLength = content.ContentLength;
        return File(content.GetStream(), "application/octet-stream");
    }
}
