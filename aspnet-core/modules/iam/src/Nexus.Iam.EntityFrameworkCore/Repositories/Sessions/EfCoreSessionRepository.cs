using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Sessions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Sessions;

public sealed class EfCoreSessionRepository : ISessionRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreSessionRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task AddAsync(UnifiedSession session)
    {
        var db = await databases.GetDbContextAsync();
        db.Sessions.Add(session);
    }

    public async Task<UnifiedSession?> LockAsync(Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Sessions.FromSqlInterpolated(
            $"""SELECT * FROM "Sessions" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct);
    }

    public async Task UpdateAsync(UnifiedSession session, UnifiedSession updated)
    {
        var db = await databases.GetDbContextAsync();
        db.Entry(session).CurrentValues.SetValues(updated);
    }

    public async Task<int> EndAsync(Guid userId, Guid? onlySessionId, Guid? exceptSessionId, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Sessions.Where(s => s.UserId == userId && s.EndedAt == null &&
            (!onlySessionId.HasValue || s.Id == onlySessionId) && s.Id != exceptSessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), ct);
    }

    public async Task<(int Total, List<OnlineSession> Items)> OnlineAsync(Guid? owner, Guid? current, int page, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = from s in db.Sessions
                    join u in db.Set<IdentityUser>() on s.UserId equals u.Id
                    where !u.IsDeleted && u.IsActive && (owner == null || s.UserId == owner)
                        && s.EndedAt == null && s.CreatedAt > now.AddHours(-UnifiedSession.LifetimeHours)
                        && s.LastActivityAt > now.AddMinutes(-UnifiedSession.IdleMinutes)
                    select new { s.Id, u.UserName, s.Device,
                        Current = s.Id == current, s.CreatedAt, s.LastActivityAt };
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Current).ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id).Skip((page - 1) * 20).Take(20)
            .Select(s => new OnlineSession(s.Id, s.UserName, s.Device, s.Current, s.CreatedAt, s.LastActivityAt)).ToListAsync(ct);
        return (total, items);
    }
}
