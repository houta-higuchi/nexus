using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Volo.Abp.Identity;

namespace Nexus.Iam.EntityFrameworkCore;

internal sealed class SecurityLogInterceptor : SaveChangesInterceptor
{
    private readonly TimeProvider time;

    public SecurityLogInterceptor(TimeProvider time)
    {
        this.time = time;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(DbContextEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context == null) return ValueTask.FromResult(result);
        foreach (var entry in eventData.Context.ChangeTracker.Entries<IdentitySecurityLog>())
        {
            if (entry.State != EntityState.Added || entry.Entity.Identity is not ("Nexus" or "Nexus.DbMigrator"))
                continue;
            // The offline security log manager can omit the timestamp and request context.
            if (entry.Entity.CreationTime == default)
                entry.Property(x => x.CreationTime).CurrentValue = time.GetUtcNow().UtcDateTime;
            if (string.IsNullOrWhiteSpace(entry.Entity.CorrelationId))
                entry.Property(x => x.CorrelationId).CurrentValue = entry.Entity.Id.ToString("N");
            foreach (var key in entry.Entity.ExtraProperties.Keys.ToArray())
                if (key is not ("TargetId" or "TargetUserId" or "RoleId" or "Role" or "Before" or "After"
                    or "TargetClient" or "Enabled"))
                    entry.Entity.ExtraProperties.Remove(key);
        }
        return ValueTask.FromResult(result);
    }
}
