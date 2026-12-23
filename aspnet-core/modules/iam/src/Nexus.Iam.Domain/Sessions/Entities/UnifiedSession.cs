namespace Nexus.Iam.Sessions;

public sealed class UnifiedSession
{
    private Guid _id;
    private Guid _userId;
    private DateTimeOffset _createdAt;
    private DateTimeOffset _lastActivityAt;
    private DateTimeOffset? _endedAt;
    private string? _device;

    public UnifiedSession(
        Guid id,
        Guid userId,
        DateTimeOffset createdAt,
        DateTimeOffset lastActivityAt,
        DateTimeOffset? endedAt,
        string? device = null)
    {
        _id = id;
        _userId = userId;
        _createdAt = createdAt;
        _lastActivityAt = lastActivityAt;
        _endedAt = endedAt;
        _device = device;
    }

    public Guid Id
    {
        get { return _id; }
        private set { _id = value; }
    }

    public Guid UserId
    {
        get { return _userId; }
        private set { _userId = value; }
    }

    public DateTimeOffset CreatedAt
    {
        get { return _createdAt; }
        private set { _createdAt = value; }
    }

    public DateTimeOffset LastActivityAt
    {
        get { return _lastActivityAt; }
        private set { _lastActivityAt = value; }
    }

    public DateTimeOffset? EndedAt
    {
        get { return _endedAt; }
        private set { _endedAt = value; }
    }

    public string? Device
    {
        get { return _device; }
        private set { _device = value; }
    }

    public const int IdleMinutes = 30;
    public const int LifetimeHours = 8;

    public UnifiedSession Touch(DateTimeOffset now)
    {
        return new UnifiedSession(Id, UserId, CreatedAt, now, EndedAt, Device);
    }

    public UnifiedSession End(DateTimeOffset now)
    {
        return new UnifiedSession(Id, UserId, CreatedAt, LastActivityAt, now, Device);
    }

    public bool IsExpired(DateTimeOffset now) =>
        now >= LastActivityAt.AddMinutes(IdleMinutes) || now >= CreatedAt.AddHours(LifetimeHours);
}
