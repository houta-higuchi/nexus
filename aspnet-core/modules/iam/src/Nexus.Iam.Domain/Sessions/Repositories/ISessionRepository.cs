namespace Nexus.Iam.Sessions;

public interface ISessionRepository
{
    Task AddAsync(UnifiedSession session);
    Task<UnifiedSession?> LockAsync(Guid id, CancellationToken ct);
    Task UpdateAsync(UnifiedSession session, UnifiedSession updated);
    Task<int> EndAsync(Guid userId, Guid? onlySessionId, Guid? exceptSessionId, DateTimeOffset now, CancellationToken ct);
    Task<(int Total, List<OnlineSession> Items)> OnlineAsync(Guid? owner, Guid? current, int page, DateTimeOffset now, CancellationToken ct);
}
