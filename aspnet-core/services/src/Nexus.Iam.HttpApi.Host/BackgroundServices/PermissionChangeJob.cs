using Nexus.BackgroundWorkers.Scheduling;
using Nexus.Iam.EntityFrameworkCore.Authorization;

namespace Nexus.Iam.HttpApi.Host.BackgroundServices;

internal sealed class PermissionChangeJob : IPeriodicJob
{
    private readonly PermissionChangeOutbox outbox;

    public PermissionChangeJob(PermissionChangeOutbox outbox)
    {
        this.outbox = outbox;
    }

    public Task RunAsync(DateTimeOffset utcNow, CancellationToken cancellationToken) =>
        outbox.PublishPendingAsync(cancellationToken);
}
