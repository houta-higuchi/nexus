namespace Nexus.File.Directories;

public interface IDirectoryRepository
{
    Task LockTreeAsync(CancellationToken ct);

    Task<VirtualDirectory[]> GetPathAsync(Guid id, CancellationToken ct);

    Task<bool> LockAndCheckContentsAsync(Guid id, CancellationToken ct);

    Task<bool> IsLargeAsync(Guid id, CancellationToken ct);

    Task<bool> DeleteBatchAsync(Guid id, CancellationToken ct);

    Task RequireWritableAsync(Guid id, CancellationToken ct);
}
