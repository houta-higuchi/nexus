using Microsoft.AspNetCore.Mvc;
using Nexus.File.Files;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Uow;

namespace Nexus.File.HttpApi.Files;

[Route("api/file/files/{fileId:guid}/versions/{versionId:guid}")]
[TypeFilter<DownloadExceptionFilter>]
[RemoteService]
public class PreviewController : ControllerBase, IPreviewAppService
{
    private readonly IPreviewAppService _preview;

    public PreviewController(IPreviewAppService preview)
    {
        _preview = preview;
    }

    [NonAction]
    public Task<IRemoteStreamContent> PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        _preview.PreviewAsync(fileId, versionId, ct);

    [HttpGet("preview")]
    [TypeFilter<FileSessionFilter>]
    [UnitOfWork(IsDisabled = true)]
    public async Task<FileResult> DisplayAsync(Guid fileId, Guid versionId, CancellationToken ct) =>
        Media(await PreviewAsync(fileId, versionId, ct));

    private FileResult Media(IRemoteStreamContent content)
    {
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "no-store";
        Response.ContentLength = content.ContentLength;
        return File(content.GetStream(), content.ContentType);
    }

    [NonAction]
    public Task<IRemoteStreamContent> SourceAsync(string name, string? ticket, CancellationToken ct) =>
        _preview.SourceAsync(name, ticket, ct);

    [HttpGet("~/internal/file-preview/{name}")]
    [Volo.Abp.Auditing.DisableAuditing]
    [ApiExplorerSettings(IgnoreApi = true)]
    [UnitOfWork(IsDisabled = true)]
    public async Task<FileResult> FetchAsync(string name, [FromQuery] string? ticket, CancellationToken ct) =>
        Media(await SourceAsync(name, ticket, ct));

    [NonAction]
    public Task<IRemoteStreamContent> ThumbnailAsync(Guid fileId, Guid versionId, string size, CancellationToken ct) =>
        _preview.ThumbnailAsync(fileId, versionId, size, ct);

    [HttpGet("thumbnail")]
    [TypeFilter<FileSessionFilter>]
    public async Task<FileResult> ImageAsync(Guid fileId, Guid versionId, [FromQuery] string size, CancellationToken ct) =>
        Media(await ThumbnailAsync(fileId, versionId, size, ct));
}
