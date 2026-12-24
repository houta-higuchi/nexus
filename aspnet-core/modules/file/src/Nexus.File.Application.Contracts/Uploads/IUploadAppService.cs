using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Nexus.File.Uploads;

public interface IUploadAppService : IApplicationService
{
    Task<UploadLookupDto> CreateAsync(CreateUploadInput input, CancellationToken ct);

    Task<UploadLookupDto> CorrectAsync(Guid uploadId, CorrectUploadInput input, CancellationToken ct);

    Task<UploadLookupDto> FindAsync(string requestId, CancellationToken ct);

    Task<UploadLookupDto> GetAsync(Guid uploadId, CancellationToken ct);

    Task UploadPartAsync(Guid uploadId, int partNumber, IRemoteStreamContent content, CancellationToken ct);

    Task CancelAsync(Guid uploadId, CancellationToken ct);

    Task<UploadLookupDto> CompleteAsync(Guid uploadId, CancellationToken ct);

    Task<UploadResultDto> UploadAsync(IRemoteStreamContent file, string? metadata, CancellationToken ct);
}
