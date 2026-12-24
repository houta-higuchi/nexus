using Volo.Abp.Application.Services;
using Volo.Abp.Content;

namespace Nexus.File.Files;

public interface IPreviewAppService : IApplicationService
{
    Task<IRemoteStreamContent> PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct);

    Task<IRemoteStreamContent> SourceAsync(string name, string? ticket, CancellationToken ct);

    Task<IRemoteStreamContent> ThumbnailAsync(Guid fileId, Guid versionId, string size, CancellationToken ct);
}
