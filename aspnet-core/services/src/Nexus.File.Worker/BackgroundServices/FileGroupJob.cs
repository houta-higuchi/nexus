using Nexus.BackgroundWorkers.Scheduling;
using Nexus.File.Tasks;

namespace Nexus.File.Worker.BackgroundServices;

internal abstract class FileGroupJob : IPeriodicJob
{
    private readonly FileGroupDispatcher _dispatcher;
    private readonly FileTaskGroup _group;

    protected FileGroupJob(FileGroupDispatcher dispatcher, FileTaskGroup group)
    {
        _dispatcher = dispatcher;
        _group = group;
    }

    public Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
        _dispatcher.DispatchAsync(_group, cancellationToken);
}
