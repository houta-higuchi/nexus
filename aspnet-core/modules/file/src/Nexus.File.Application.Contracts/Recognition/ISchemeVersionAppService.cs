using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.File.Recognition;

[RemoteService(false)]
public interface ISchemeVersionAppService : IApplicationService
{
    Task<SchemeTrialDto> RunTrialAsync(Guid schemeId, RunSchemeTrialInput input, CancellationToken ct);
    Task<SchemeTrialDto> GetTrialAsync(Guid schemeId, Guid trialId, CancellationToken ct);
    Task<SchemeSelectionDto> GetSelectionAsync(Guid schemeId, CancellationToken ct);
    Task<SchemeVersionDto> GetVersionAsync(Guid schemeId, long revision, CancellationToken ct);
    Task<SchemeSelectionDto> PublishAsync(Guid schemeId, PublishSchemeInput input, CancellationToken ct);
    Task<SchemeSelectionDto> RollbackAsync(Guid schemeId, long selectionRevision, long revision, CancellationToken ct);
    Task<SchemeSelectionDto> DisableAsync(Guid schemeId, long selectionRevision, CancellationToken ct);
}
