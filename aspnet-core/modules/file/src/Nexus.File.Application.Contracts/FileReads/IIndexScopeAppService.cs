using Volo.Abp.Application.Services;

namespace Nexus.File.FileReads;

public interface IIndexScopeAppService : IApplicationService
{
    Task<SourceRevisionDto> RevisionAsync(Guid scopeId, CancellationToken ct);

    Task<SourcePageDto> MembersAsync(Guid scopeId, SourcePageInput input, CancellationToken ct);
}
