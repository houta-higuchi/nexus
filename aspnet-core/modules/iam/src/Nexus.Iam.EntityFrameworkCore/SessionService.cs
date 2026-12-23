using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public interface ILogoutNotifications
{
    Task<Dictionary<string, Uri>> TargetsAsync(string subject, Guid sid, CancellationToken ct);
    Task SendAsync(string audience, Uri endpoint, Guid sid);
}

public sealed record UnifiedSession(Guid Id, Guid UserId, DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt, DateTimeOffset? EndedAt, string? Device = null);

public sealed class SessionService(IDbContextProvider<IamDbContext> databases, TimeProvider time,
    AdminAccess authorization, Volo.Abp.Uow.IUnitOfWorkManager units, Volo.Abp.Users.ICurrentUser actor,
    OpenIddict.Abstractions.IOpenIddictAuthorizationManager grants, IdentitySecurityLogManager audit) : ITransientDependency
{
    public async Task<Guid> CreateAsync(Guid userId, string? device = null)
    {
        var now = time.GetUtcNow();
        var session = new UnifiedSession(Guid.NewGuid(), userId, now, now, null, device);
        (await databases.GetDbContextAsync()).Sessions.Add(session);
        return session.Id;
    }

    public async Task<object> OnlineAsync(Guid? owner, Guid? current, int page, CancellationToken ct)
    {
        if (owner == null) await authorization.RequireAsync(ct, "IAM.Sessions");
        else authorization.RequireOwner(owner);
        var db = await databases.GetDbContextAsync();
        var now = time.GetUtcNow();
        var query = from s in db.Sessions
                    join u in db.Set<IdentityUser>() on s.UserId equals u.Id
                    where !u.IsDeleted && u.IsActive && (owner == null || s.UserId == owner)
                        && s.EndedAt == null && s.CreatedAt > now.AddHours(-8)
                        && s.LastActivityAt > now.AddMinutes(-30)
                    select new { s.Id, u.UserName, Device = s.Device ?? "未知设备",
                        Current = s.Id == current, s.CreatedAt, s.LastActivityAt };
        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.Current).ThenByDescending(x => x.CreatedAt)
            .ThenBy(x => x.Id).Skip((page - 1) * 20).Take(20).ToListAsync(ct);
        return new { total, items };
    }

    // Caller keeps the transactional unit open until token issuance finishes.
    public async Task<bool> ValidateAsync(ClaimsPrincipal? principal, bool activity, CancellationToken ct)
    {
        if (!Guid.TryParse(principal?.FindFirst("sid")?.Value, out var id) ||
            !Guid.TryParse(principal?.FindFirst("sub")?.Value, out var userId)) return false;
        var db = await databases.GetDbContextAsync();
        var session = await db.Sessions.FromSqlInterpolated(
            $"""SELECT * FROM "Sessions" WHERE "Id" = {id} FOR UPDATE""").SingleOrDefaultAsync(ct);
        if (session == null || session.UserId != userId || session.EndedAt != null) return false;

        var now = time.GetUtcNow();
        if (now >= session.LastActivityAt.AddMinutes(30) || now >= session.CreatedAt.AddHours(8))
        {
            db.Entry(session).CurrentValues.SetValues(session with { EndedAt = now });
            await audit.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = "Nexus", Action = "SessionExpired", UserName = principal?.FindFirst("name")?.Value ?? userId.ToString()
            });
            return false;
        }
        if (activity && now > session.LastActivityAt)
            db.Entry(session).CurrentValues.SetValues(session with { LastActivityAt = now });
        return true;
    }

    public async Task<Guid?> LogoutAsync(ClaimsPrincipal principal, string application, CancellationToken ct)
    {
        if (!await ValidateAsync(principal, false, ct)) return null;
        var id = Guid.Parse(principal.FindFirst("sid")!.Value);
        var userId = Guid.Parse(principal.FindFirst("sub")!.Value);
        if (await RevokeAsync(userId, id, ct: ct) != 1) return null;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = "Logout", ClientId = application,
            UserName = principal.FindFirst("name")?.Value ?? userId.ToString()
        });
        return id;
    }

    public async Task<bool> EndDeviceAsync(Guid owner, Guid id, Guid current, ILogoutNotifications logout, CancellationToken ct)
    {
        if (actor.Id != owner || await RevokeAsync(owner, id, current, ct) == 0) return false;
        await audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = "DeviceLogout", UserName = actor.UserName, ClientId = "SSO"
        });
        await NotifyAsync(owner, id, logout, ct);
        return true;
    }

    public async Task NotifyAsync(Guid owner, Guid id, ILogoutNotifications logout, CancellationToken ct)
    {
        var targets = await logout.TargetsAsync(owner.ToString(), id, ct);
        units.Current!.OnCompleted(() => Task.WhenAll(targets.Select(t => logout.SendAsync(t.Key, t.Value, id))));
    }

    public Task<int> RevokeAfterPasswordResetAsync(Volo.Abp.Identity.IdentityUser user)
    {
        if (!user.ShouldChangePasswordOnNextLogin) throw new InvalidOperationException("Expected a temporary password.");
        return RevokeAsync(user.Id);
    }

    internal async Task<int> RevokeAsync(Guid userId, Guid? onlySessionId = null, Guid? exceptSessionId = null,
        CancellationToken ct = default)
    {
        var db = await databases.GetDbContextAsync();
        var now = time.GetUtcNow();
        var count = await db.Sessions.Where(s => s.UserId == userId && s.EndedAt == null &&
            (!onlySessionId.HasValue || s.Id == onlySessionId) && s.Id != exceptSessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), ct);
        if (onlySessionId == null && exceptSessionId == null)
            await grants.RevokeBySubjectAsync(userId.ToString(), ct);
        return count;
    }
}
