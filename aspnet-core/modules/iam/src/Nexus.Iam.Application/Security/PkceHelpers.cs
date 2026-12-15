using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Nexus.Iam.Security;

public static class PkceHelpers
{
    private const int VerifierMinLength = 43;
    private const int VerifierMaxLength = 128;

    private static readonly Regex VerifierPattern = new(
        "^[A-Za-z0-9_-]+$",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    public static string GenerateCodeVerifier()
    {
        return CryptoHelpers.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
    }

    public static string ComputeS256Challenge(string verifier)
    {
        ArgumentNullException.ThrowIfNull(verifier);
        var digest = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return CryptoHelpers.Base64UrlEncode(digest);
    }

    public static bool IsValidCodeVerifier(string? verifier)
    {
        if (string.IsNullOrEmpty(verifier))
        {
            return false;
        }

        if (verifier.Length < VerifierMinLength || verifier.Length > VerifierMaxLength)
        {
            return false;
        }

        return VerifierPattern.IsMatch(verifier);
    }

    public static bool VerifyS256(string? verifier, string? challenge)
    {
        if (!IsValidCodeVerifier(verifier) || string.IsNullOrEmpty(challenge))
        {
            return false;
        }

        var expected = ComputeS256Challenge(verifier!);
        var expectedBytes = Encoding.ASCII.GetBytes(expected);
        var challengeBytes = Encoding.ASCII.GetBytes(challenge);

        return expectedBytes.Length == challengeBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, challengeBytes);
    }
}
