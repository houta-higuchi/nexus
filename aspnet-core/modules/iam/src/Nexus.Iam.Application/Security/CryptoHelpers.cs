using System.Security.Cryptography;
using System.Text;

namespace Nexus.Iam.Security;

public static class CryptoHelpers
{
    public static string ComputeAtHash(string accessToken)
    {
        ArgumentNullException.ThrowIfNull(accessToken);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(accessToken));
        return Base64UrlEncode(digest.AsSpan(0, 16).ToArray());
    }

    public static string Sha256Hex(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    public static string Base64UrlEncode(byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static bool TryBase64UrlDecode(string? value, out byte[] bytes)
    {
        bytes = Array.Empty<byte>();
        if (value is null)
        {
            return false;
        }

        var text = value.Replace('-', '+').Replace('_', '/');
        switch (text.Length % 4)
        {
            case 2:
                text += "==";
                break;
            case 3:
                text += "=";
                break;
            case 1:
                return false;
        }

        try
        {
            bytes = Convert.FromBase64String(text);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
