namespace Nexus.File.Tasks;

public interface IFileTaskHandler
{
    FileTaskGroup GetGroup();

    Task ScheduleAsync(CancellationToken ct) => Task.CompletedTask;

    Task PrepareAsync(FileTask task, CancellationToken ct);

    Task CommitAsync(FileTask task, CancellationToken ct);

    Task FailedAsync(FileTask task, Exception error, CancellationToken ct) => Task.CompletedTask;
}
