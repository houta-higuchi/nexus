using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Host;

internal sealed class AuditCleanup(IServiceScopeFactory scopes, TimeProvider clock,
    ILogger<AuditCleanup> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(24), clock);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin();
                await scope.ServiceProvider.GetRequiredService<SecurityHistory>()
                    .PurgeAsync(clock.GetUtcNow().UtcDateTime, stoppingToken);
                await unit.CompleteAsync(stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "IAM security log cleanup failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
