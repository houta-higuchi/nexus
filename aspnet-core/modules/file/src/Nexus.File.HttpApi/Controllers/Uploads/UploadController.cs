using Microsoft.AspNetCore.Mvc;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp.Auditing;
using Volo.Abp.Content;
using Volo.Abp.Uow;
using Volo.Abp;

namespace Nexus.File.HttpApi.Uploads;

[Route("api/file/uploads")]
[TypeFilter<UploadAuthorizationFilter>]
[UnitOfWork(IsDisabled = true)]
[DisableAuditing]
[RemoteService]
public class UploadController : ControllerBase, IUploadAppService
{
    private readonly IUploadAppService _uploads;

    public UploadController(IUploadAppService uploads)
    {
        _uploads = uploads;
    }

    [HttpPost]
    public Task<UploadLookupDto> CreateAsync([FromBody] CreateUploadInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid || input == null) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return _uploads.CreateAsync(input, ct);
    }

    [HttpPatch("{uploadId:guid}/metadata")]
    public Task<UploadLookupDto> CorrectAsync(Guid uploadId, [FromBody] CorrectUploadInput input, CancellationToken ct)
    {
        if (!ModelState.IsValid || input == null) throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return _uploads.CorrectAsync(uploadId, input, ct);
    }

    [HttpGet("by-request/{requestId}")]
    public Task<UploadLookupDto> FindAsync(string requestId, CancellationToken ct) =>
        _uploads.FindAsync(requestId, ct);

    [HttpGet("{uploadId:guid}")]
    public Task<UploadLookupDto> GetAsync(Guid uploadId, CancellationToken ct) =>
        _uploads.GetAsync(uploadId, ct);

    [HttpPut("{uploadId:guid}/parts/{partNumber:int}")]
    [Consumes("application/octet-stream")]
    public async Task UploadPartAsync(Guid uploadId, int partNumber,
        [ModelBinder(typeof(PartContentBinder))] IRemoteStreamContent content, CancellationToken ct)
    {
        await _uploads.UploadPartAsync(uploadId, partNumber, content, ct);
        Response.StatusCode = 204;
    }

    [HttpDelete("{uploadId:guid}")]
    public async Task CancelAsync(Guid uploadId, CancellationToken ct)
    {
        await _uploads.CancelAsync(uploadId, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("{uploadId:guid}/complete")]
    public async Task<UploadLookupDto> CompleteAsync(Guid uploadId, CancellationToken ct)
    {
        var result = await _uploads.CompleteAsync(uploadId, ct);
        if (result.Status == "Merging") Response.StatusCode = 202;
        return result;
    }

    [HttpPost("/api/file/files")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimits.MaxFileSize + 8 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimits.MaxFileSize + 1, MemoryBufferThreshold = 65536)]
    public async Task<UploadResultDto> UploadAsync([FromForm] IRemoteStreamContent file,
        [FromForm] string? metadata, CancellationToken ct)
    {
        var form = await Request.ReadFormAsync(ct);
        if (form.Files.Count != 1 || form.Files[0].Name != "file" || form["metadata"].Count > 1)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return await _uploads.UploadAsync(file, metadata, ct);
    }
}
