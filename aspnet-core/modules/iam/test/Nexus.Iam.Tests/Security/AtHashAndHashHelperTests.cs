using System.Security.Cryptography;
using System.Text;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class AtHashAndHashHelperTests
{
    [Fact]
    public void CryptoHelpers_ComputeAtHashAndDigestHashes()
    {
        const string accessToken =
            "eyJhbGciOiJIUzI1NiIsInR5cCI6ImF0K2p3dCJ9.eyJzdWIiOiJ1c2VyLTEifQ.c2lnbmF0dXJl";
        var sha256 = SHA256.HashData(Encoding.ASCII.GetBytes(accessToken));
        var expectedAtHash = Base64Url(sha256.AsSpan(0, 16).ToArray());

        var atHash = CryptoHelpers.ComputeAtHash(accessToken);
        Assert.Equal(expectedAtHash, atHash);
        Assert.Equal(22, atHash.Length);
        Assert.DoesNotContain("=", atHash);
        Assert.NotEqual(atHash, CryptoHelpers.ComputeAtHash(accessToken + "x"));

        var digest = CryptoHelpers.Sha256Hex(accessToken);
        var digestAgain = CryptoHelpers.Sha256Hex(accessToken);
        Assert.Equal(digest, digestAgain);
        Assert.Equal(64, digest.Length);
        Assert.Matches("^[0-9a-f]{64}$", digest);
        Assert.NotEqual(accessToken, digest);
        Assert.DoesNotContain(accessToken, digest, StringComparison.Ordinal);
        Assert.Equal(Convert.ToHexString(sha256).ToLowerInvariant(), digest);

        var sessionHash = CryptoHelpers.Sha256Hex("session-token-value");
        var codeHash = CryptoHelpers.Sha256Hex("authorization-code-value");
        var jtiHash = CryptoHelpers.Sha256Hex("jti-value");

        Assert.NotEqual(sessionHash, codeHash);
        Assert.NotEqual(sessionHash, jtiHash);
        Assert.NotEqual(codeHash, jtiHash);

        foreach (var hash in new[] { sessionHash, codeHash, jtiHash })
        {
            Assert.Equal(64, hash.Length);
            Assert.Matches("^[0-9a-f]{64}$", hash);
            Assert.DoesNotContain("session-token-value", hash, StringComparison.Ordinal);
            Assert.DoesNotContain("authorization-code-value", hash, StringComparison.Ordinal);
            Assert.DoesNotContain("jti-value", hash, StringComparison.Ordinal);
        }
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }
}
