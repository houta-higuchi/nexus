namespace Nexus.File.Tasks;

public interface IFileTaskRepository
{
    Task<FileTask[]> ClaimAsync(FileTaskGroup group, int limit, TimeSpan duration, CancellationToken ct);

    Task<bool> RenewAsync(FileTask task, TimeSpan duration, CancellationToken ct);

    Task<bool> CommitAsync(FileTask task, string? checkpoint, CancellationToken ct);

    Task<bool> FailAsync(FileTask task, string reason, TimeSpan? delay, CancellationToken ct);

    Task<FileTask?> LockAsync(Guid id, CancellationToken ct);
}
