using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.File.Recognition;

[RemoteService(false)]
public interface ILegacyTagSourceAppService : IApplicationService
{
    Task<LegacyTagSourceDto?> GetAsync(Guid fileId, Guid versionId, long tagRevision, Guid tagId, Guid? tagValueId,
        CancellationToken ct);
}
