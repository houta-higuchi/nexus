using Autofac.Features.OwnedInstances;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.BackgroundWorkers.Configuration;

namespace Nexus.BackgroundWorkers.Scheduling;

internal sealed class PeriodicWorker<TJob> : BackgroundService where TJob : class, IPeriodicJob
{
    private readonly Func<Owned<PeriodicJobRunner<TJob>>> createRunner;
    private readonly TimeProvider clock;
    private readonly ILogger<PeriodicWorker<TJob>> logger;
    private readonly PeriodicWorkerOptions<TJob> options;

    public PeriodicWorker(
        Func<Owned<PeriodicJobRunner<TJob>>> createRunner,
        TimeProvider clock,
        ILogger<PeriodicWorker<TJob>> logger,
        IOptions<PeriodicWorkerOptions<TJob>> options)
    {
        this.createRunner = createRunner;
        this.clock = clock;
        this.logger = logger;
        this.options = options.Value;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(options.Period, clock);
        if (options.RunOnStart) await RunOnceAsync(stoppingToken);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken stoppingToken)
    {
        try
        {
            stoppingToken.ThrowIfCancellationRequested();
            await using var runner = createRunner();
            await runner.Value.RunAsync(clock.GetUtcNow(), options.UseTransactionalUnitOfWork, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception error)
        {
            logger.LogError("Periodic job {Job} failed with {ErrorType}", typeof(TJob).Name, error.GetType().Name);
        }
    }
}
