using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public sealed record UnifiedSession(Guid Id, Guid UserId, DateTimeOffset CreatedAt,
    DateTimeOffset LastActivityAt, DateTimeOffset? EndedAt);

public sealed class SessionService(IDbContextProvider<IamDbContext> databases, TimeProvider time,
    IdentitySecurityLogManager audit) : ITransientDependency
{
    public async Task<Guid> CreateAsync(Guid userId)
    {
        var now = time.GetUtcNow();
        var session = new UnifiedSession(Guid.NewGuid(), userId, now, now, null);
        (await databases.GetDbContextAsync()).Sessions.Add(session);
        return session.Id;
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

    public async Task<int> RevokeAsync(Guid userId, Guid? onlySessionId = null, Guid? exceptSessionId = null,
        CancellationToken ct = default)
    {
        var db = await databases.GetDbContextAsync();
        var now = time.GetUtcNow();
        return await db.Sessions.Where(s => s.UserId == userId && s.EndedAt == null &&
            (!onlySessionId.HasValue || s.Id == onlySessionId) && s.Id != exceptSessionId)
            .ExecuteUpdateAsync(set => set.SetProperty(s => s.EndedAt, now), ct);
    }
}
