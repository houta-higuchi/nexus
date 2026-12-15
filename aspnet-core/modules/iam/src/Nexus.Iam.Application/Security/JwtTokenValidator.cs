using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexus.Iam.Configuration;
using Nexus.Iam.Constants;

namespace Nexus.Iam.Security;

public sealed class JwtAccessTokenValidationResult
{
    private JwtAccessTokenValidationResult()
    {
    }

    public bool IsValid { get; private init; }

    public string? Error { get; private init; }

    public string? Subject { get; private init; }

    public string? ClientId { get; private init; }

    public string? SessionId { get; private init; }

    public int? TokenVersion { get; private init; }

    public string? Jti { get; private init; }

    public static JwtAccessTokenValidationResult Invalid(string error)
    {
        return new JwtAccessTokenValidationResult
        {
            IsValid = false,
            Error = error
        };
    }

    public static JwtAccessTokenValidationResult Valid(
        string subject,
        string clientId,
        string sessionId,
        int tokenVersion,
        string jti)
    {
        return new JwtAccessTokenValidationResult
        {
            IsValid = true,
            Subject = subject,
            ClientId = clientId,
            SessionId = sessionId,
            TokenVersion = tokenVersion,
            Jti = jti
        };
    }
}

public sealed class JwtTokenValidator
{
    private readonly IamOptions _options;
    private readonly TimeProvider _timeProvider;

    public JwtTokenValidator(IamOptions options, TimeProvider? timeProvider = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public JwtAccessTokenValidationResult ValidateAccessToken(string? token)
    {
        try
        {
            return ValidateCore(token);
        }
        catch (Exception)
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }
    }

    private JwtAccessTokenValidationResult ValidateCore(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }

        var parts = token!.Split('.');
        if (parts.Length != 3
            || parts[0].Length == 0
            || parts[1].Length == 0
            || parts[2].Length == 0)
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }

        if (!CryptoHelpers.TryBase64UrlDecode(parts[0], out var headerBytes)
            || !CryptoHelpers.TryBase64UrlDecode(parts[1], out var payloadBytes)
            || !CryptoHelpers.TryBase64UrlDecode(parts[2], out var signatureBytes))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }

        using var headerDocument = ParseJsonObject(headerBytes);
        using var payloadDocument = ParseJsonObject(payloadBytes);
        if (headerDocument is null || payloadDocument is null)
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }

        var header = headerDocument.RootElement;
        var payload = payloadDocument.RootElement;

        if (!TryGetString(header, "alg", out var alg)
            || !string.Equals(alg, "HS256", StringComparison.Ordinal))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_algorithm");
        }

        if (!TryGetString(header, "typ", out var typ)
            || !string.Equals(typ, IamDomainConstants.AccessTokenType, StringComparison.Ordinal))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_type");
        }

        var signingKey = _options.Jwt?.SigningKey;
        if (string.IsNullOrWhiteSpace(signingKey))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token");
        }

        var signingInput = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        var expectedSignature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(signingKey!),
            signingInput);

        if (signatureBytes.Length != expectedSignature.Length
            || !CryptographicOperations.FixedTimeEquals(expectedSignature, signatureBytes))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_signature");
        }

        if (!TryGetString(payload, "iss", out var issuer)
            || !string.Equals(issuer, _options.OAuth?.Issuer, StringComparison.Ordinal))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_issuer");
        }

        if (!TryGetString(payload, "sub", out var subject)
            || string.IsNullOrWhiteSpace(subject))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetString(payload, "sid", out var sessionId)
            || string.IsNullOrWhiteSpace(sessionId))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetString(payload, "jti", out var jti)
            || string.IsNullOrWhiteSpace(jti))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetString(payload, "token_use", out var tokenUse)
            || !string.Equals(tokenUse, IamDomainConstants.AccessTokenUse, StringComparison.Ordinal))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_token_use");
        }

        if (!TryGetString(payload, "client_id", out var clientId)
            || string.IsNullOrWhiteSpace(clientId))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetLong(payload, "ver", out var ver) || ver < int.MinValue || ver > int.MaxValue)
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetLong(payload, "exp", out var exp))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetLong(payload, "nbf", out var nbf))
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        if (!TryGetAudiences(payload, out var audiences) || audiences.Count == 0)
        {
            return JwtAccessTokenValidationResult.Invalid("missing_claim");
        }

        var registeredClients = new HashSet<string>(
            _options.OAuth?.Clients?.Select(client => client.ClientId) ?? Array.Empty<string>(),
            StringComparer.Ordinal);

        if (!audiences.All(audience => registeredClients.Contains(audience))
            || !audiences.Contains(clientId, StringComparer.Ordinal))
        {
            return JwtAccessTokenValidationResult.Invalid("invalid_audience");
        }

        var nowSeconds = _timeProvider.GetUtcNow().ToUnixTimeSeconds();
        var skew = Math.Max(0, _options.Jwt?.ClockSkewSeconds ?? 0);

        if (nowSeconds > exp + skew)
        {
            return JwtAccessTokenValidationResult.Invalid("token_expired");
        }

        if (nowSeconds < nbf - skew)
        {
            return JwtAccessTokenValidationResult.Invalid("token_not_yet_valid");
        }

        return JwtAccessTokenValidationResult.Valid(
            subject,
            clientId,
            sessionId,
            (int)ver,
            jti);
    }

    private static JsonDocument? ParseJsonObject(byte[] bytes)
    {
        try
        {
            var document = JsonDocument.Parse(bytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                document.Dispose();
                return null;
            }

            return document;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetString(JsonElement element, string name, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String)
        {
            return false;
        }

        var parsed = property.GetString();
        if (parsed is null)
        {
            return false;
        }

        value = parsed;
        return true;
    }

    private static bool TryGetLong(JsonElement element, string name, out long value)
    {
        value = 0;
        if (!element.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.Number)
        {
            return false;
        }

        return property.TryGetInt64(out value);
    }

    private static bool TryGetAudiences(JsonElement payload, out List<string> audiences)
    {
        audiences = new List<string>();
        if (!payload.TryGetProperty("aud", out var aud))
        {
            return false;
        }

        if (aud.ValueKind == JsonValueKind.String)
        {
            var single = aud.GetString();
            if (string.IsNullOrWhiteSpace(single))
            {
                return false;
            }

            audiences.Add(single!);
            return true;
        }

        if (aud.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        foreach (var item in aud.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String)
            {
                return false;
            }

            var value = item.GetString();
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            audiences.Add(value!);
        }

        return true;
    }
}
