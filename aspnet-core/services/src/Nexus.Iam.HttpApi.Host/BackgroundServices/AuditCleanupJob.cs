using Nexus.BackgroundWorkers.Scheduling;
using Nexus.Iam.Auditing;

namespace Nexus.Iam.HttpApi.Host.BackgroundServices;

internal sealed class AuditCleanupJob : IPeriodicJob
{
    private readonly ISecurityHistoryAppService history;

    public AuditCleanupJob(ISecurityHistoryAppService history)
    {
        this.history = history;
    }

    public Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
        history.PurgeAsync(utcNow.UtcDateTime, cancellationToken);
}
