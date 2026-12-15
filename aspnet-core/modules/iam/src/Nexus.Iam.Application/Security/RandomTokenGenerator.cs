using System.Security.Cryptography;

namespace Nexus.Iam.Security;

public static class RandomTokenGenerator
{
    public const int DefaultByteCount = 32;

    public static string GenerateState() => GenerateToken(DefaultByteCount);

    public static string GenerateNonce() => GenerateToken(DefaultByteCount);

    public static string GenerateSessionToken() => GenerateToken(DefaultByteCount);

    public static string GenerateAuthorizationCode() => GenerateToken(DefaultByteCount);

    public static string GenerateToken(int byteCount)
    {
        if (byteCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(byteCount));
        }

        return CryptoHelpers.Base64UrlEncode(RandomNumberGenerator.GetBytes(byteCount));
    }
}
