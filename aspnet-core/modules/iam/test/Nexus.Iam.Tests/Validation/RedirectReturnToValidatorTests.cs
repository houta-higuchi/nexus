using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Validation;

public class RedirectReturnToValidatorTests
{
    [Fact]
    public void RedirectAndReturnToValidators_RequireExactConfiguredTargets()
    {
        var whitelist = new[]
        {
            "http://localhost:5666/",
            "http://localhost:5667/callback",
            "https://app.example.com/login?next=1"
        };

        Assert.True(RedirectUriValidator.Validate("http://localhost:5666/", whitelist).IsValid);
        Assert.True(RedirectUriValidator.Validate("http://localhost:5667/callback", whitelist).IsValid);
        Assert.True(RedirectUriValidator.Validate("https://app.example.com/login?next=1", whitelist).IsValid);

        Assert.False(RedirectUriValidator.Validate("http://localhost:5666", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666/extra", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666//", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5667/callback/", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5667/callback?x=1", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5667/call%62ack", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://LOCALHOST:5666/", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666/#frag", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666/?q=1", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://evil.example/", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://user:pass@localhost:5666/", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("ftp://localhost:5666/", whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate(null, whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate(string.Empty, whitelist).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666/", Array.Empty<string>()).IsValid);
        Assert.False(RedirectUriValidator.Validate("http://localhost:5666/", null).IsValid);

        const string issuer = "http://localhost:5000";
        Assert.True(ReturnToValidator.Validate("http://localhost:5000/api/oauth/authorize", issuer).IsValid);
        Assert.True(ReturnToValidator.Validate(
            "http://localhost:5000/api/oauth/authorize?response_type=code&client_id=iam-admin&redirect_uri=http%3A%2F%2Flocalhost%3A5666%2F&state=abc&code_challenge=xyz&code_challenge_method=S256",
            issuer).IsValid);
        Assert.True(ReturnToValidator.Validate(
            "http://localhost:5000/api/oauth/authorize?return_to=http://evil.example/",
            issuer).IsValid);

        Assert.False(ReturnToValidator.Validate("http://localhost:5001/api/oauth/authorize?x=1", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("https://localhost:5000/api/oauth/authorize?x=1", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://evil.example/api/oauth/authorize?x=1", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://localhost:5000/api/oauth/token?x=1", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://localhost:5000/api/oauth/authorize/", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://localhost:5000/api/oauth/authorize-extra", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://user:pass@localhost:5000/api/oauth/authorize", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("/api/oauth/authorize", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("//localhost:5000/api/oauth/authorize", issuer).IsValid);
        Assert.False(ReturnToValidator.Validate(null, issuer).IsValid);
        Assert.False(ReturnToValidator.Validate(string.Empty, issuer).IsValid);
        Assert.False(ReturnToValidator.Validate("http://localhost:5000/api/oauth/authorize", null).IsValid);
        Assert.False(ReturnToValidator.Validate("http://localhost:5000/api/oauth/authorize", string.Empty).IsValid);
    }
}
