using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class RevocationAndTokenVersionTests
{
    [Fact]
    public void RevocationAndTokenVersion_RejectsMismatchAndRevokedJti()
    {
        const string jti = "jti-abc-123";
        var jtiHash = CryptoHelpers.Sha256Hex(jti);

        // Baseline: existing, enabled user, matching token version, jti hash not revoked.
        Assert.True(TokenValidationRules.Validate(CreateContext(jti: jti)).IsValid);

        // TokenVersion mismatch in both directions.
        Assert.False(TokenValidationRules.Validate(
            CreateContext(userTokenVersion: 2, tokenVersion: 3)).IsValid);
        Assert.False(TokenValidationRules.Validate(
            CreateContext(userTokenVersion: 4, tokenVersion: 3)).IsValid);

        // Disabled or missing user.
        Assert.False(TokenValidationRules.Validate(
            CreateContext(userEnabled: false)).IsValid);
        Assert.False(TokenValidationRules.Validate(
            CreateContext(userExists: false)).IsValid);

        // Revocation is compared against the SHA-256 hash of the jti.
        Assert.False(TokenValidationRules.Validate(
            CreateContext(jti: jti, revoked: new[] { jtiHash })).IsValid);

        // A raw jti in the revoked list must not match; only hashes count.
        Assert.True(TokenValidationRules.Validate(
            CreateContext(jti: jti, revoked: new[] { jti })).IsValid);

        // Other hashes do not revoke this token.
        Assert.True(TokenValidationRules.Validate(
            CreateContext(jti: jti, revoked: new[] { CryptoHelpers.Sha256Hex("other-jti") })).IsValid);

        // Blank jti is rejected even when everything else is valid.
        Assert.False(TokenValidationRules.Validate(CreateContext(jti: string.Empty)).IsValid);
        Assert.False(TokenValidationRules.Validate(CreateContext(jti: "   ")).IsValid);
    }

    private static TokenValidationContext CreateContext(
        bool userExists = true,
        bool userEnabled = true,
        int userTokenVersion = 3,
        int tokenVersion = 3,
        string jti = "jti-abc-123",
        IReadOnlyCollection<string>? revoked = null)
    {
        return new TokenValidationContext
        {
            UserExists = userExists,
            UserEnabled = userEnabled,
            UserTokenVersion = userTokenVersion,
            TokenVersion = tokenVersion,
            Jti = jti,
            RevokedJtiHashes = revoked ?? Array.Empty<string>()
        };
    }
}
