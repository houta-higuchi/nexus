namespace Nexus.BackgroundWorkers.Scheduling;

public interface IPeriodicJob
{
    Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken);
}
