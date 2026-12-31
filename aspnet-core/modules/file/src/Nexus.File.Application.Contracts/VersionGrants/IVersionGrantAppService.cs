using Volo.Abp.Application.Services;

namespace Nexus.File.VersionGrants;

public interface IVersionGrantAppService : IApplicationService
{
    Task<LaunchReceiptDto> LaunchAsync(FileSelectionInput input, CancellationToken ct);
    Task<FileChoicesDto> CurrentAsync(string? cursor, CancellationToken ct);
    Task<FileChoicesDto> VersionsAsync(Guid fileId, string? cursor, CancellationToken ct);
    Task<VersionGrantListDto> ListAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task GrantServiceAsync(Guid fileId, ServiceGrantInput input, CancellationToken ct);
    Task RevokeServiceAsync(Guid fileId, Guid grantId, CancellationToken ct);
    Task<GrantSourcesDto> SourcesAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task<RemainingAccessDto> RemainingAsync(Guid fileId, Guid versionId, InspectGrantInput input, CancellationToken ct);
    Task RevokeAllAsync(Guid fileId, Guid grantId, CancellationToken ct);
    Task GrantAllAsync(Guid fileId, WholeGrantInput input, CancellationToken ct);
    Task CreateAsync(Guid fileId, Guid versionId, VersionGrantInput input, CancellationToken ct);
    Task RevokeAsync(Guid fileId, Guid versionId, Guid grantId, CancellationToken ct);
    Task PreviewAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task DownloadAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task QaAsync(Guid fileId, Guid versionId, CancellationToken ct);
    Task IndexAsync(Guid fileId, Guid versionId, CancellationToken ct);
}
