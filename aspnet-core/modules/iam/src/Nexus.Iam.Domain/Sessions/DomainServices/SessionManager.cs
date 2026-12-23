using Volo.Abp.Domain.Services;
using Volo.Abp.Guids;

namespace Nexus.Iam.Sessions;

public class SessionManager : DomainService
{
    private readonly ISessionRepository repository;
    private readonly TimeProvider time;
    private readonly SessionRevocation revocation;
    private readonly SimpleGuidGenerator sessionIds;

    public SessionManager(
        ISessionRepository repository,
        TimeProvider time,
        SessionRevocation revocation,
        SimpleGuidGenerator sessionIds)
    {
        this.repository = repository;
        this.time = time;
        this.revocation = revocation;
        this.sessionIds = sessionIds;
    }

    public async Task<Guid> CreateAsync(Guid userId, string? device = null)
    {
        var now = time.GetUtcNow();
        var session = new UnifiedSession(sessionIds.Create(), userId, now, now, null, device);
        await repository.AddAsync(session);
        return session.Id;
    }

    public async Task<SessionState> ValidateAsync(Guid userId, Guid id, bool activity, CancellationToken ct)
    {
        var session = await repository.LockAsync(id, ct);
        if (session == null || session.UserId != userId || session.EndedAt != null) return SessionState.Invalid;
        var now = time.GetUtcNow();
        if (session.IsExpired(now))
        {
            await repository.UpdateAsync(session, session.End(now));
            return SessionState.Expired;
        }
        if (activity && now > session.LastActivityAt)
            await repository.UpdateAsync(session, session.Touch(now));
        return SessionState.Active;
    }

    public async Task<bool> EndAsync(Guid owner, Guid id, Guid? except, CancellationToken ct)
    {
        return await revocation.RevokeAsync(owner, id, except, ct) == 1;
    }
}
