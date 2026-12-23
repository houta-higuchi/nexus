using Nexus.Iam.Authentication;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Authentication;

public class LoginPolicyTests
{
    public LoginPolicyTests()
    {
    }

    [Theory]
    [InlineData("Locked", LoginOutcome.InvalidCredentials)]
    [InlineData("Disabled", LoginOutcome.InvalidCredentials)]
    [InlineData("UnknownUser", LoginOutcome.InvalidCredentials)]
    [InlineData("BadPassword", LoginOutcome.InvalidCredentials)]
    [InlineData("AdditionalSteps", LoginOutcome.Challenge)]
    [InlineData("AccessDenied", LoginOutcome.AccessDenied)]
    [InlineData("Unexpected", LoginOutcome.InvalidCredentials)]
    public void Login_failures_reveal_only_the_permitted_outcome(string reason, LoginOutcome expected)
    {
        var result = new LoginResult(null, reason, null, false);
        Assert.Equal(expected, result.Outcome);
    }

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
