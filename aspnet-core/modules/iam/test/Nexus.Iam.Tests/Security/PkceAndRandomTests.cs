using System.Security.Cryptography;
using System.Text;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class PkceAndRandomTests
{
    [Fact]
    public void PkceHelpers_GenerateS256ChallengeAndRandomValues()
    {
        var verifier = PkceHelpers.GenerateCodeVerifier();
        Assert.InRange(verifier.Length, 43, 128);
        Assert.Matches("^[A-Za-z0-9_-]+$", verifier);
        var secondVerifier = PkceHelpers.GenerateCodeVerifier();
        Assert.NotEqual(verifier, secondVerifier);

        var challenge = PkceHelpers.ComputeS256Challenge(verifier);
        var expectedChallenge = Base64Url(
            SHA256.HashData(Encoding.ASCII.GetBytes(verifier)));
        Assert.Equal(expectedChallenge, challenge);
        Assert.DoesNotContain("=", challenge);
        Assert.Equal(43, challenge.Length);
        Assert.True(PkceHelpers.VerifyS256(verifier, challenge));

        var tamperedChallenge = challenge.Substring(0, 42) + (challenge[42] == 'A' ? 'B' : 'A');
        Assert.False(PkceHelpers.VerifyS256(verifier, tamperedChallenge));

        // Verifier length/charset boundaries: 43/44/128 valid; 42/129/invalid chars rejected.
        Assert.True(PkceHelpers.IsValidCodeVerifier(new string('A', 43)));
        Assert.True(PkceHelpers.IsValidCodeVerifier(new string('B', 44)));
        Assert.True(PkceHelpers.IsValidCodeVerifier(new string('C', 128)));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 42)));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 129)));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 42) + "+"));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 42) + "="));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 42) + "/"));
        Assert.False(PkceHelpers.IsValidCodeVerifier(new string('A', 42) + " "));
        Assert.False(PkceHelpers.IsValidCodeVerifier(null));
        Assert.False(PkceHelpers.IsValidCodeVerifier(string.Empty));
        Assert.False(PkceHelpers.IsValidCodeVerifier("short"));

        var fixedVerifier = new string('A', 43);
        var fixedChallenge = Base64Url(
            SHA256.HashData(Encoding.ASCII.GetBytes(fixedVerifier)));
        Assert.True(PkceHelpers.VerifyS256(fixedVerifier, fixedChallenge));
        Assert.False(PkceHelpers.VerifyS256(new string('A', 42), fixedChallenge));
        Assert.False(PkceHelpers.VerifyS256(fixedVerifier, "not-a-challenge"));

        var generators = new Func<string>[]
        {
            RandomTokenGenerator.GenerateState,
            RandomTokenGenerator.GenerateNonce,
            RandomTokenGenerator.GenerateSessionToken,
            RandomTokenGenerator.GenerateAuthorizationCode
        };

        foreach (var generator in generators)
        {
            var values = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < 20; i++)
            {
                var value = generator();
                Assert.False(string.IsNullOrWhiteSpace(value));
                Assert.Matches("^[A-Za-z0-9_-]+$", value);
                var bytes = FromBase64Url(value);
                Assert.True(bytes.Length >= 32, $"expected at least 256 bits, got {bytes.Length} bytes");
                Assert.True(values.Add(value), "random value repeated");
            }
        }

        var token = RandomTokenGenerator.GenerateToken(32);
        Assert.True(FromBase64Url(token).Length >= 32);
    }

    private static string Base64Url(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static byte[] FromBase64Url(string value)
    {
        var text = value.Replace('-', '+').Replace('_', '/');
        switch (text.Length % 4)
        {
            case 2:
                text += "==";
                break;
            case 3:
                text += "=";
                break;
        }
        return Convert.FromBase64String(text);
    }
}
