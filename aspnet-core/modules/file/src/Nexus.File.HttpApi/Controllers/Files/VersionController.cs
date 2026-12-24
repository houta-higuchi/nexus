using System.Net.Http.Headers;
using Microsoft.AspNetCore.Mvc;
using Nexus.File.Files;
using Volo.Abp;
using Volo.Abp.Content;
using Volo.Abp.Uow;

namespace Nexus.File.HttpApi.Files;

[Route("api/file/files/{fileId:guid}")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
public class VersionController : ControllerBase, IVersionAppService
{
    private readonly IVersionAppService _versions;

    public VersionController(IVersionAppService versions)
    {
        _versions = versions;
    }

    [HttpPost("versions/{versionId:guid}/restore")]
    public Task<VersionDto> RestoreAsync(Guid fileId, Guid versionId, [FromBody] RestoreVersionInput input, CancellationToken ct) =>
        _versions.RestoreAsync(fileId, versionId, input, ct);

    [NonAction]
    public Task<VersionDto> GetAsync(Guid fileId, Guid? versionId, CancellationToken ct) =>
        _versions.GetAsync(fileId, versionId, ct);

    [NonAction]
    public Task<IRemoteStreamContent> OpenReadAsync(Guid fileId, Guid versionId, long offset, long count, CancellationToken ct) =>
        _versions.OpenReadAsync(fileId, versionId, offset, count, ct);

    [TypeFilter<DownloadExceptionFilter>]
    [HttpGet("download")]
    [HttpGet("versions/{versionId:guid}/download")]
    [UnitOfWork(IsDisabled = true)]
    public async Task<IActionResult> DownloadAsync(Guid fileId, [FromRoute] Guid? versionId,
        [FromHeader(Name = "Range")] string? range, [FromHeader(Name = "If-Range")] string? ifRange, CancellationToken ct)
    {
        var version = await GetAsync(fileId, versionId, ct);
        var tag = $"\"{version.VersionId}\"";
        var size = version.Size;
        Response.Headers.ETag = tag;
        Response.Headers.AcceptRanges = "bytes";

        long start = 0;
        var count = size;
        var partial = false;
        if ((!Request.Headers.ContainsKey("If-Range") || ifRange == tag) && RangeHeaderValue.TryParse(range, out var header) &&
            header.Unit.Equals("bytes", StringComparison.OrdinalIgnoreCase) && header.Ranges.Count == 1)
        {
            var item = header.Ranges.Single();
            start = item.From ?? Math.Max(0, size - item.To!.Value);
            if (start >= size)
            {
                Response.Headers.ContentRange = new ContentRangeHeaderValue(size).ToString();
                return StatusCode(StatusCodes.Status416RangeNotSatisfiable);
            }
            var end = item.From.HasValue && item.To.HasValue ? Math.Min(item.To.Value, size - 1) : size - 1;
            count = end - start + 1;
            partial = true;
        }

        // 用同一次解析得到的版本 ID 打开内容，期间即使有新的提交也不更换版本。
        var content = await OpenReadAsync(fileId, version.VersionId, start, count, ct);
        if (partial)
        {
            Response.StatusCode = StatusCodes.Status206PartialContent;
            Response.Headers.ContentRange = new ContentRangeHeaderValue(start, start + count - 1, size).ToString();
        }
        Response.ContentLength = count;
        return File(content.GetStream(), "application/octet-stream", version.FileName);
    }
}
