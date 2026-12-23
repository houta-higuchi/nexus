using Volo.Abp.Uow;

namespace Nexus.BackgroundWorkers.Scheduling;

internal sealed class PeriodicJobRunner<TJob> where TJob : class, IPeriodicJob
{
    private readonly TJob job;
    private readonly IUnitOfWorkManager units;

    public PeriodicJobRunner(TJob job, IUnitOfWorkManager units)
    {
        this.job = job;
        this.units = units;
    }

    public async Task RunAsync(DateTimeOffset utcNow, bool transactional, CancellationToken cancellationToken)
    {
        using var unit = transactional ? units.Begin(requiresNew: true, isTransactional: true) : null;
        await job.RunAsync(utcNow, cancellationToken);
        if (unit != null)
        {
            cancellationToken.ThrowIfCancellationRequested();
            await unit.CompleteAsync(cancellationToken);
        }
    }
}
