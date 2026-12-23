namespace Nexus.Iam;

public sealed class OnlineSession
{
    private readonly Guid _id;
    private readonly string _userName;
    private readonly string? _device;
    private readonly bool _current;
    private readonly DateTimeOffset _createdAt;
    private readonly DateTimeOffset _lastActivityAt;

    public OnlineSession(
        Guid id,
        string userName,
        string? device,
        bool current,
        DateTimeOffset createdAt,
        DateTimeOffset lastActivityAt)
    {
        _id = id;
        _userName = userName;
        _device = device;
        _current = current;
        _createdAt = createdAt;
        _lastActivityAt = lastActivityAt;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string UserName
    {
        get { return _userName; }
    }

    public string? Device
    {
        get { return _device; }
    }

    public bool Current
    {
        get { return _current; }
    }

    public DateTimeOffset CreatedAt
    {
        get { return _createdAt; }
    }

    public DateTimeOffset LastActivityAt
    {
        get { return _lastActivityAt; }
    }
}

public interface ISessionRepository
{
    Task AddAsync(UnifiedSession session);
    Task<UnifiedSession?> LockAsync(Guid id, CancellationToken ct);
    Task UpdateAsync(UnifiedSession session, UnifiedSession updated);
    Task<int> EndAsync(Guid userId, Guid? onlySessionId, Guid? exceptSessionId, DateTimeOffset now, CancellationToken ct);
    Task<(int Total, List<OnlineSession> Items)> OnlineAsync(Guid? owner, Guid? current, int page, DateTimeOffset now, CancellationToken ct);
}
