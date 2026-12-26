using Nexus.BackgroundWorkers.Scheduling;
using Nexus.File.FileReads;

namespace Nexus.File.Worker.BackgroundServices;

public sealed class SourceDispatchJob : IPeriodicJob
{
    private readonly SourceDispatch dispatch;

    public SourceDispatchJob(SourceDispatch dispatch)
    {
        this.dispatch = dispatch;
    }

    public async Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        await dispatch.RunAsync(deadline.Token);
    }
}
