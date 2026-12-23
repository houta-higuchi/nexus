using Nexus.Iam.Auditing;
using Volo.Abp.Uow;

namespace Nexus.Iam.HttpApi.Host.BackgroundServices;

internal sealed class AuditCleanupJob
{
    private readonly IUnitOfWorkManager units;
    private readonly ISecurityHistoryAppService history;
    private readonly TimeProvider clock;

    public AuditCleanupJob(IUnitOfWorkManager units, ISecurityHistoryAppService history, TimeProvider clock)
    {
        this.units = units;
        this.history = history;
        this.clock = clock;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        using var unit = units.Begin();
        await history.PurgeAsync(clock.GetUtcNow().UtcDateTime, ct);
        await unit.CompleteAsync(ct);
    }
}
