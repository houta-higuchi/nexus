using Nexus.Iam;
using Xunit;

public class LoginPolicyTests
{
    [Fact]
    public void Successful_authentication_starts_a_new_sequence()
    {
        var now = DateTimeOffset.UnixEpoch;
        var attempts = new LoginAttempts(4);
        Assert.Equal(now.AddMinutes(15), attempts.Failed(now).LockedUntil);
        Assert.Equal(0, attempts.Succeeded().Count);
        var next = attempts.Succeeded().Failed(now);
        Assert.Equal(1, next.Count);
        Assert.Null(next.LockedUntil);
    }
}
