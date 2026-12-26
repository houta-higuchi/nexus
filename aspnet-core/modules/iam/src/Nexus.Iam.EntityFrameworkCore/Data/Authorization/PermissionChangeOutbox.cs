using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EventBus.Distributed;
using Volo.Abp.Uow;

namespace Nexus.Iam.EntityFrameworkCore.Authorization;

public sealed class PermissionChangeOutbox : ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;
    private readonly IDistributedEventBus events;
    private readonly IUnitOfWorkManager units;

    public PermissionChangeOutbox(IDbContextProvider<IamDbContext> databases, IDistributedEventBus events,
        IUnitOfWorkManager units)
    {
        this.databases = databases;
        this.events = events;
        this.units = units;
    }

    public async Task PublishPendingAsync(CancellationToken ct)
    {
        // Never see a caller's uncommitted changes or hold a database transaction across a broker call.
        using var unit = units.Begin(requiresNew: true, isTransactional: false);
        var db = await databases.GetDbContextAsync();
        var pending = await db.Database.SqlQueryRaw<PermissionChanged>("""
            SELECT event_id AS "EventId", 'default' AS "Tenant", kind AS "Kind", object_id AS "ObjectId",
                   version AS "Version", pending_at AS "OccurredAt"
              FROM iam_authorization_versions
             WHERE pending_at IS NOT NULL
             ORDER BY pending_at, event_id LIMIT 100
            """).ToListAsync(ct);
        foreach (var change in pending)
        {
            ct.ThrowIfCancellationRequested();
            await events.PublishAsync(change, onUnitOfWorkComplete: false, useOutbox: false);
            // Multiple senders can repeat the same event. Only clear this exact generation.
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE iam_authorization_versions SET pending_at = NULL
                 WHERE kind = {change.Kind} AND object_id = {change.ObjectId} AND event_id = {change.EventId}
                """, ct);
        }
        await unit.CompleteAsync(ct);
    }
}
