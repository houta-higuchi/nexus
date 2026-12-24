using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Nexus.File.Files;

public interface IVersionAppService : IApplicationService
{
    Task<VersionDto> RestoreAsync(Guid fileId, Guid versionId, RestoreVersionInput input, CancellationToken ct);

    Task<VersionDto> GetAsync(Guid fileId, Guid? versionId, CancellationToken ct);

    Task<IRemoteStreamContent> OpenReadAsync(Guid fileId, Guid versionId, long offset, long count, CancellationToken ct);
}
