namespace Nexus.Iam.Sessions;

public sealed class SessionIdentityDto
{
    private readonly Guid _userId;
    private readonly Guid _sessionId;
    private readonly string? _name;

    public SessionIdentityDto(Guid userId, Guid sessionId, string? name)
    {
        _userId = userId;
        _sessionId = sessionId;
        _name = name;
    }

    public Guid UserId
    {
        get { return _userId; }
    }

    public Guid SessionId
    {
        get { return _sessionId; }
    }

    public string? Name
    {
        get { return _name; }
    }
}
