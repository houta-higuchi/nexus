namespace Nexus.File.Files;

public interface IRecycleRepository
{
    Task<IQueryable<StoredFile>> DeletedAsync();
    Task DeleteAsync(Guid id, Guid? actor, DateTime now, CancellationToken ct);
    Task RestoreAsync(Guid id, CancellationToken ct);
    Task<bool> RetiredAsync(string tenant, Guid fileId, Guid versionId, CancellationToken ct);
    Task PurgeAsync(Guid id, DateTime? cutoff, CancellationToken ct);
}
