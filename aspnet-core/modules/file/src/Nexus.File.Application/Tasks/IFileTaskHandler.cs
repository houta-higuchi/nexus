namespace Nexus.File.Tasks;

public interface IFileTaskHandler
{
    FileTaskGroup GetGroup();

    Task PrepareAsync(FileTask task, CancellationToken ct);

    Task CommitAsync(FileTask task, CancellationToken ct);

    Task FailedAsync(FileTask task, Exception error, CancellationToken ct) => Task.CompletedTask;
}
