namespace Nexus.Iam.Authentication;

public readonly struct LoginAttempts
{
    private readonly int _count;
    private readonly DateTimeOffset? _lockedUntil;

    public LoginAttempts(int count, DateTimeOffset? lockedUntil = null)
    {
        _count = count;
        _lockedUntil = lockedUntil;
    }

    public int Count
    {
        get { return _count; }
    }

    public DateTimeOffset? LockedUntil
    {
        get { return _lockedUntil; }
    }

    public LoginAttempts Failed(DateTimeOffset now) =>
        Count >= 4 ? new(0, now.AddMinutes(15)) : new(Count + 1);

    public LoginAttempts Succeeded() => new(0);
}
