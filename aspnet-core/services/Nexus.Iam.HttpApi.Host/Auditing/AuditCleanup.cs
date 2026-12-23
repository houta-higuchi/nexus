using Autofac.Features.OwnedInstances;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Host.Auditing;

internal sealed class AuditCleanup : BackgroundService
{
    private readonly Func<Owned<AuditCleanupJob>> createJob;
    private readonly TimeProvider clock;
    private readonly ILogger<AuditCleanup> logger;

    public AuditCleanup(
        Func<Owned<AuditCleanupJob>> createJob,
        TimeProvider clock,
        ILogger<AuditCleanup> logger)
    {
        this.createJob = createJob;
        this.clock = clock;
        this.logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
        do
        {
            try
            {
                using var job = createJob();
                await job.Value.RunAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "IAM security log cleanup failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
