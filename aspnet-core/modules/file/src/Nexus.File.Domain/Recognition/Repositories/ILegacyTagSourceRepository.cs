namespace Nexus.File.Recognition;

public interface ILegacyTagSourceRepository
{
    Task<bool> HasActiveLinksAsync(Guid[] linkIds, CancellationToken ct);
    Task<bool> HasActiveTagAsync(Guid tagId, CancellationToken ct);
    Task<bool> IsActiveAsync(Guid fileId, Guid versionId, long tagRevision, Guid tagId, Guid? tagValueId,
        CancellationToken ct);
}
