using Volo.Abp.Content;
using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public interface IIndexReadAppService : IApplicationService
{
    Task<FileMetadataDto> MetadataAsync(Guid fileId, Guid versionId, CancellationToken ct);

    Task<IRemoteStreamContent> ContentAsync(Guid fileId, Guid versionId, CancellationToken ct);
}
