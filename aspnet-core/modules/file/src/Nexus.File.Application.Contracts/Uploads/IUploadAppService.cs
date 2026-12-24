using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Nexus.File.Uploads;

public interface IUploadAppService : IApplicationService
{
    Task<UploadResultDto> UploadAsync(IRemoteStreamContent file, string? metadata, CancellationToken ct);
}
