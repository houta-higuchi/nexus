using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Nexus.File.FileReads;

public interface IFileReadAppService : IApplicationService
{
    Task<IRemoteStreamContent> DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task<byte[]> PageAsync(Guid fileId, Guid versionId, PageInput input, CancellationToken ct);
    Task<PreviewLinesDto> LinesAsync(Guid fileId, Guid versionId, LineRangeInput input, CancellationToken ct);
    Task<FileMetadataDto> CurrentAsync(Guid fileId, CancellationToken ct);
    Task CheckAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct);
    Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct);
    Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, bool requireCurrent, CancellationToken ct);
}
