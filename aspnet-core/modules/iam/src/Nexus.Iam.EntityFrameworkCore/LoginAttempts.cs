namespace Nexus.Iam;

public readonly record struct LoginAttempts(int Count, DateTimeOffset? LockedUntil = null)
{
    public LoginAttempts Failed(DateTimeOffset now) =>
        Count >= 4 ? new(0, now.AddMinutes(15)) : new(Count + 1);

    public LoginAttempts Succeeded() => new(0);
}
