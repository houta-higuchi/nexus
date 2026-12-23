using Nexus.Iam.Authentication;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.Application.Tests.Authentication;

public class UnsuccessfulLoginMappingTests
{
    public UnsuccessfulLoginMappingTests()
    {
    }

    [Theory]
    [InlineData("UnknownUser", LoginOutcome.InvalidCredentials)]
    [InlineData("Locked", LoginOutcome.InvalidCredentials)]
    [InlineData("Disabled", LoginOutcome.InvalidCredentials)]
    [InlineData("BadPassword", LoginOutcome.InvalidCredentials)]
    [InlineData("AccessDenied", LoginOutcome.AccessDenied)]
    [InlineData("AdditionalSteps", LoginOutcome.Challenge)]
    [InlineData("AdditionalSteps", LoginOutcome.Challenge, true)]
    public void Unsuccessful_login_hides_identifiers(string reason, LoginOutcome expected, bool invalid = false)
    {
        var user = reason == "UnknownUser" ? null : new IdentityUser(Guid.NewGuid(), "reader", "reader@example.org");
        var result = new LoginResult(user, reason, null, invalid);

        var response = LoginResultMapper.MapUnsuccessful(result);

        Assert.Equal(expected, response.Outcome);
        Assert.Null(response.UserId);
        Assert.Null(response.SessionId);
        if (expected == LoginOutcome.Challenge)
        {
            Assert.NotNull(response.Challenge);
            Assert.Equal("password", response.Challenge.Step);
            Assert.Equal(invalid, response.Challenge.Invalid);
        }
        else
        {
            Assert.Null(response.Challenge);
        }
    }
}
