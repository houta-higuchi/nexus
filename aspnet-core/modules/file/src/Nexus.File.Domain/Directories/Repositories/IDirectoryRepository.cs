namespace Nexus.File.Directories;

public interface IDirectoryRepository
{
    Task<IQueryable<Guid>> SubtreeAsync(Guid id);

    Task RequireUnmanagedAsync(Guid id, bool deleting, CancellationToken ct);

    Task<(Guid[] Maintained, Guid[] Roots)> ProtectionAsync(Guid[] ids, CancellationToken ct);

    Task LockTreeAsync(CancellationToken ct);

    Task<VirtualDirectory[]> GetPathAsync(Guid id, CancellationToken ct);

    Task<bool> LockAndCheckContentsAsync(Guid id, CancellationToken ct);

    Task<bool> IsLargeAsync(Guid id, CancellationToken ct);

    Task<int> DeleteBatchAsync(Guid id, CancellationToken ct);

    Task RequireWritableAsync(Guid id, CancellationToken ct);
}
