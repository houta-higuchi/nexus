using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Nexus.Iam.Configuration;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class JwtTokenValidatorTests
{
    private const string SigningKey = "unit-test-signing-key-0123456789abcdef";

    [Fact]
    public void JwtTokenValidator_RejectsInvalidTokensAndClaimMismatches()
    {
        var options = CreateOptions();
        var now = new DateTimeOffset(2026, 1, 15, 8, 30, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var service = new JwtTokenService(options, timeProvider);
        var validator = new JwtTokenValidator(options, timeProvider);

        var request = new JwtTokenIssueRequest
        {
            UserId = Guid.NewGuid(),
            Username = "alice",
            DisplayName = "Alice",
            ClientId = "iam-admin",
            SessionId = Guid.NewGuid(),
            Scope = "openid",
            TokenVersion = 3,
            Nonce = "nonce",
            AuthTime = now.AddMinutes(-5)
        };
        var issued = service.IssueTokens(request);

        // Baseline valid access token.
        var baseline = validator.ValidateAccessToken(issued.AccessToken);
        Assert.True(baseline.IsValid, baseline.Error);
        Assert.Equal(request.UserId, Guid.Parse(baseline.Subject!));
        Assert.Equal("iam-admin", baseline.ClientId);
        Assert.Equal(request.SessionId, Guid.Parse(baseline.SessionId!));
        Assert.Equal(request.TokenVersion, baseline.TokenVersion!.Value);
        Assert.False(string.IsNullOrWhiteSpace(baseline.Jti));

        var (header, payload) = Decode(issued.AccessToken);
        var nowSeconds = now.ToUnixTimeSeconds();

        // Tampered signature.
        var parts = issued.AccessToken.Split('.');
        var signature = parts[2];
        var tamperedSignature = (signature[0] == 'A' ? 'B' : 'A') + signature.Substring(1);
        AssertRejected(validator, $"{parts[0]}.{parts[1]}.{tamperedSignature}");

        // alg=none with empty signature.
        var noneHeader = Clone(header);
        noneHeader["alg"] = "none";
        AssertRejected(validator, BuildUnsignedToken(noneHeader, payload));

        // Non-HS256 algorithm (HS384) signed with the configured key.
        var hs384Header = Clone(header);
        hs384Header["alg"] = "HS384";
        AssertRejected(validator, SignToken(hs384Header, payload, SigningKey, useSha384: true));

        // Wrong header typ.
        var wrongTypHeader = Clone(header);
        wrongTypHeader["typ"] = "JWT";
        AssertRejected(validator, SignToken(wrongTypHeader, payload, SigningKey));

        // Wrong token_use or id_token presented as access token.
        var wrongUsePayload = Clone(payload);
        wrongUsePayload["token_use"] = "id";
        AssertRejected(validator, SignToken(header, wrongUsePayload, SigningKey));
        AssertRejected(validator, issued.IdToken);

        // Wrong issuer.
        var wrongIssuerPayload = Clone(payload);
        wrongIssuerPayload["iss"] = "http://evil.example";
        AssertRejected(validator, SignToken(header, wrongIssuerPayload, SigningKey));

        // Unknown audience.
        var unknownAudiencePayload = Clone(payload);
        unknownAudiencePayload["aud"] = "unknown-client";
        AssertRejected(validator, SignToken(header, unknownAudiencePayload, SigningKey));

        // Audience mismatches client_id.
        var mismatchedAudiencePayload = Clone(payload);
        mismatchedAudiencePayload["aud"] = "file-admin";
        mismatchedAudiencePayload["client_id"] = "iam-admin";
        AssertRejected(validator, SignToken(header, mismatchedAudiencePayload, SigningKey));

        // Missing required claims.
        foreach (var requiredClaim in new[] { "sub", "sid", "jti", "ver", "token_use", "aud" })
        {
            var missingPayload = Clone(payload);
            missingPayload.Remove(requiredClaim);
            AssertRejected(validator, SignToken(header, missingPayload, SigningKey));
        }

        // Expired token.
        var expiredPayload = Clone(payload);
        expiredPayload["iat"] = nowSeconds - 120;
        expiredPayload["nbf"] = nowSeconds - 120;
        expiredPayload["exp"] = nowSeconds - 1;
        AssertRejected(validator, SignToken(header, expiredPayload, SigningKey));

        // Not yet valid nbf with ClockSkewSeconds = 0.
        var notYetValidPayload = Clone(payload);
        notYetValidPayload["iat"] = nowSeconds - 1;
        notYetValidPayload["nbf"] = nowSeconds + 5;
        notYetValidPayload["exp"] = nowSeconds + 3600;
        AssertRejected(validator, SignToken(header, notYetValidPayload, SigningKey));

        // Malformed input never throws and is rejected.
        AssertRejected(validator, "not-a-jwt");
        AssertRejected(validator, "a.b");
        AssertRejected(validator, "a.b.c");
        AssertRejected(validator, string.Empty);
        AssertRejected(validator, null);
    }

    private static void AssertRejected(JwtTokenValidator validator, string? token)
    {
        var result = validator.ValidateAccessToken(token);
        Assert.False(result.IsValid, "token should have been rejected");
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
        Assert.DoesNotContain(SigningKey, result.Error!, StringComparison.Ordinal);
        Assert.DoesNotContain("eyJ", result.Error!, StringComparison.Ordinal);
    }

    private static IamOptions CreateOptions()
    {
        return new IamOptions
        {
            Database = new DatabaseOptions { Path = "data/test-nexus-iam.db" },
            Auth = new AuthOptions
            {
                SessionLifetimeMinutes = 480,
                AccessTokenLifetimeMinutes = 60,
                AuthorizationCodeLifetimeSeconds = 60,
                CookieName = "nexus_iam_session",
                CookieSecure = false
            },
            Jwt = new JwtOptions
            {
                SigningKey = SigningKey,
                ClockSkewSeconds = 0
            },
            OAuth = new OAuthOptions
            {
                Issuer = "http://localhost:5000",
                SsoLoginUrl = "http://localhost:5668/login",
                Clients = new List<OAuthClientOptions>
                {
                    new OAuthClientOptions { ClientId = "iam-admin", Name = "IAM 管理后台" },
                    new OAuthClientOptions { ClientId = "file-admin", Name = "文件管理后台" }
                },
                RedirectWhitelist = new Dictionary<string, List<string>>
                {
                    ["iam-admin"] = new List<string> { "http://localhost:5666/" },
                    ["file-admin"] = new List<string> { "http://localhost:5667/" }
                }
            }
        };
    }

    private static JsonObject Clone(JsonObject source)
    {
        return (JsonObject)source.DeepClone();
    }

    private static (JsonObject Header, JsonObject Payload) Decode(string token)
    {
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        var header = JsonNode.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[0])))!.AsObject();
        var payload = JsonNode.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[1])))!.AsObject();
        return (header, payload);
    }

    private static string BuildUnsignedToken(JsonObject header, JsonObject payload)
    {
        return Base64UrlEncode(Encoding.UTF8.GetBytes(header.ToJsonString()))
            + "."
            + Base64UrlEncode(Encoding.UTF8.GetBytes(payload.ToJsonString()))
            + ".";
    }

    private static string SignToken(
        JsonObject header,
        JsonObject payload,
        string signingKey,
        bool useSha384 = false)
    {
        var headerSegment = Base64UrlEncode(Encoding.UTF8.GetBytes(header.ToJsonString()));
        var payloadSegment = Base64UrlEncode(Encoding.UTF8.GetBytes(payload.ToJsonString()));
        var signedData = Encoding.ASCII.GetBytes(headerSegment + "." + payloadSegment);
        var key = Encoding.UTF8.GetBytes(signingKey);
        byte[] signature = useSha384
            ? HMACSHA384.HashData(key, signedData)
            : HMACSHA256.HashData(key, signedData);
        return headerSegment + "." + payloadSegment + "." + Base64UrlEncode(signature);
    }

    private static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static byte[] Base64UrlDecode(string value)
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

    private sealed class FixedTimeProvider : TimeProvider
    {
        private readonly DateTimeOffset _utcNow;

        public FixedTimeProvider(DateTimeOffset utcNow)
        {
            _utcNow = utcNow;
        }

        public override DateTimeOffset GetUtcNow() => _utcNow;
    }
}
