using System.Diagnostics;
using Nexus.BackgroundWorkers.Scheduling;
using Volo.Abp.Uow;

namespace Nexus.BackgroundWorkers.Tests.Scheduling;

internal sealed class ProbeJob : IPeriodicJob, IAsyncDisposable
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.WorkerTests");
    private readonly JobRuns runs;
    private readonly IUnitOfWorkManager units;
    private IUnitOfWork? unit;
    private DateTimeOffset start;

    public readonly TaskCompletionSource Finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Disposed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public ProbeJob(JobRuns runs, IUnitOfWorkManager units)
    {
        this.runs = runs;
        this.units = units;
    }

    public IUnitOfWork? Unit
    {
        get { return unit; }
    }

    public DateTimeOffset Start
    {
        get { return start; }
    }

    public Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken)
    {
        unit = units.Current;
        start = utcNow;
        runs.Started(this);
        return Finish.Task.WaitAsync(cancellationToken);
    }

    public ValueTask DisposeAsync()
    {
        using var activity = Source.StartActivity("test.dispose");
        Disposed.SetResult();
        return ValueTask.CompletedTask;
    }
}
