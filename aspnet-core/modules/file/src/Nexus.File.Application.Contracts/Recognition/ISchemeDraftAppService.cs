using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.File.Recognition;

[RemoteService(false)]
public interface ISchemeDraftAppService : IApplicationService
{
    Task<SchemeDraftDto> GetAsync(Guid schemeId, CancellationToken ct);
    Task<long> SaveAsync(Guid schemeId, SaveSchemeDraftInput input, CancellationToken ct);
    Task<SchemePreviewDto> PreviewAsync(Guid schemeId, PreviewSchemeInput input, CancellationToken ct);
}
