namespace Nexus.Iam.Authorization;

public sealed class FileQaCall
{
    private readonly Guid _id;
    private readonly Guid _chain;
    private readonly DateTimeOffset _expiresAt;
    private readonly bool _used;

    public FileQaCall(Guid id, Guid chain, DateTimeOffset expiresAt, bool used)
    {
        _id = id;
        _chain = chain;
        _expiresAt = expiresAt;
        _used = used;
    }

    public Guid Id { get { return _id; } }
    public Guid Chain { get { return _chain; } }
    public DateTimeOffset ExpiresAt { get { return _expiresAt; } }
    public bool Used { get { return _used; } }
}
