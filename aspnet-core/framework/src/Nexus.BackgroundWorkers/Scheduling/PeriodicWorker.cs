using System.Diagnostics;
using Autofac.Features.OwnedInstances;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.BackgroundWorkers.Configuration;
using Nexus.Observability.Configuration;

namespace Nexus.BackgroundWorkers.Scheduling;

internal sealed class PeriodicWorker<TJob> : BackgroundService where TJob : class, IPeriodicJob
{
    private readonly Func<Owned<PeriodicJobRunner<TJob>>> createRunner;
    private readonly TimeProvider clock;
    private readonly ILogger<PeriodicWorker<TJob>> logger;
    private readonly PeriodicWorkerOptions<TJob> options;
    private readonly TelemetryHost? telemetry;
    private readonly bool trace;

    public PeriodicWorker(
        Func<Owned<PeriodicJobRunner<TJob>>> createRunner,
        TimeProvider clock,
        ILogger<PeriodicWorker<TJob>> logger,
        IOptions<PeriodicWorkerOptions<TJob>> options,
        IOptions<ObservabilityOptions> observability,
        TelemetryHost? telemetry = null)
    {
        this.createRunner = createRunner;
        this.clock = clock;
        this.logger = logger;
        this.options = options.Value;
        this.telemetry = telemetry;
        trace = telemetry != null && observability.Value.Tracing && observability.Value.BackgroundWorkers;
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
        stoppingToken.ThrowIfCancellationRequested();
        using var owner = telemetry?.Enter();
        // 启动宿主时可能已有外层 Activity。每一轮都要从独立根开始。
        Activity.Current = null;
        var job = typeof(TJob).Name;
        var start = clock.GetTimestamp();
        using var activity = trace ? WorkerTelemetry.Start(job) : null;
        var result = "success";
        try
        {
            await using var runner = createRunner();
            await runner.Value.RunAsync(clock.GetUtcNow(), options.UseTransactionalUnitOfWork, stoppingToken);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            result = "cancelled";
            throw;
        }
        catch (Exception error)
        {
            result = "failure";
            logger.LogError(WorkerTelemetry.Failure, job, error.GetType().Name);
        }
        finally
        {
            logger.LogInformation(WorkerTelemetry.Summary, job, result);
            if (telemetry != null) WorkerTelemetry.Finish(activity, job, result, clock, start);
        }
    }
}
