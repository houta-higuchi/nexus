using Microsoft.AspNetCore.Mvc;
using Nexus.File.Errors;
using Nexus.File.Uploads;
using Volo.Abp.Auditing;
using Volo.Abp.Content;
using Volo.Abp.Uow;
using Volo.Abp;

namespace Nexus.File.HttpApi.Uploads;

[Route("api/file/files")]
[RemoteService]
public class UploadController : ControllerBase, IUploadAppService
{
    private readonly IUploadAppService _uploads;

    public UploadController(IUploadAppService uploads)
    {
        _uploads = uploads;
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [TypeFilter<UploadAuthorizationFilter>]
    [UnitOfWork(IsDisabled = true)]
    [DisableAuditing]
    public async Task<UploadResultDto> UploadAsync([FromForm] IRemoteStreamContent file,
        [FromForm] string? metadata, CancellationToken ct)
    {
        var form = await Request.ReadFormAsync(ct);
        if (form.Files.Count != 1 || form.Files[0].Name != "file" || form["metadata"].Count > 1)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return await _uploads.UploadAsync(file, metadata, ct);
    }
}
