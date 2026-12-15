using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Nexus.Iam.Configuration;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.Tests.Security;

public class JwtTokenServiceTests
{
    private const string SigningKey = "unit-test-signing-key-0123456789abcdef";

    [Fact]
    public void JwtTokenService_IssuesAccessAndIdTokensWithExpectedHeadersAndClaims()
    {
        var options = CreateOptions(60);
        var now = new DateTimeOffset(2026, 1, 15, 8, 30, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(now);
        var service = new JwtTokenService(options, timeProvider);

        var request = new JwtTokenIssueRequest
        {
            UserId = Guid.NewGuid(),
            Username = "alice",
            DisplayName = "Alice 管理员",
            ClientId = "iam-admin",
            SessionId = Guid.NewGuid(),
            Scope = "openid profile",
            TokenVersion = 7,
            Nonce = "unit-test-nonce-value",
            AuthTime = now.AddMinutes(-10)
        };

        var result = service.IssueTokens(request);

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.False(string.IsNullOrWhiteSpace(result.IdToken));
        Assert.Equal(3600, result.ExpiresIn);
        Assert.Equal(now.ToUnixTimeSeconds(), result.IssuedAt.ToUnixTimeSeconds());

        var access = Decode(result.AccessToken);
        var id = Decode(result.IdToken);
        Assert.True(VerifySignature(result.AccessToken, SigningKey), "access token signature mismatch");
        Assert.True(VerifySignature(result.IdToken, SigningKey), "id token signature mismatch");

        // Access token header
        Assert.Equal("HS256", GetString(access.Header, "alg"));
        Assert.Equal("at+jwt", GetString(access.Header, "typ"));

        // Access token claims
        var nowSeconds = now.ToUnixTimeSeconds();
        Assert.Equal("http://localhost:5000", GetString(access.Payload, "iss"));
        Assert.Equal(request.UserId, Guid.Parse(GetString(access.Payload, "sub")));
        Assert.Contains("iam-admin", GetAudiences(access.Payload));
        Assert.Equal("iam-admin", GetString(access.Payload, "client_id"));
        Assert.Equal(request.SessionId, Guid.Parse(GetString(access.Payload, "sid")));
        var accessJti = GetString(access.Payload, "jti");
        Assert.False(string.IsNullOrWhiteSpace(accessJti));
        Assert.Equal(nowSeconds, GetLong(access.Payload, "iat"));
        Assert.Equal(nowSeconds, GetLong(access.Payload, "nbf"));
        Assert.Equal(nowSeconds + 3600, GetLong(access.Payload, "exp"));
        Assert.Equal("openid profile", GetString(access.Payload, "scope"));
        Assert.Equal(7, GetLong(access.Payload, "ver"));
        Assert.Equal("access", GetString(access.Payload, "token_use"));
        AssertNoSensitiveClaims(access.Payload);

        // ID token header
        Assert.Equal("HS256", GetString(id.Header, "alg"));
        Assert.Equal("JWT", GetString(id.Header, "typ"));

        // ID token claims
        Assert.Equal("http://localhost:5000", GetString(id.Payload, "iss"));
        Assert.Equal(request.UserId, Guid.Parse(GetString(id.Payload, "sub")));
        Assert.Contains("iam-admin", GetAudiences(id.Payload));
        Assert.Equal("iam-admin", GetString(id.Payload, "azp"));
        Assert.Equal(nowSeconds, GetLong(id.Payload, "iat"));
        Assert.Equal(nowSeconds + 3600, GetLong(id.Payload, "exp"));
        Assert.Equal(request.AuthTime.ToUnixTimeSeconds(), GetLong(id.Payload, "auth_time"));
        Assert.Equal("unit-test-nonce-value", GetString(id.Payload, "nonce"));
        Assert.Equal(CryptoHelpers.ComputeAtHash(result.AccessToken), GetString(id.Payload, "at_hash"));
        Assert.Equal(request.SessionId, Guid.Parse(GetString(id.Payload, "sid")));
        Assert.Equal("alice", GetString(id.Payload, "preferred_username"));
        Assert.Equal("Alice 管理员", GetString(id.Payload, "name"));
        Assert.Equal("id", GetString(id.Payload, "token_use"));
        AssertNoSensitiveClaims(id.Payload);

        // A second issuance uses a new jti and token values; nonce is only present when requested.
        var second = service.IssueTokens(new JwtTokenIssueRequest
        {
            UserId = request.UserId,
            Username = request.Username,
            DisplayName = request.DisplayName,
            ClientId = request.ClientId,
            SessionId = request.SessionId,
            Scope = request.Scope,
            TokenVersion = request.TokenVersion,
            Nonce = null,
            AuthTime = request.AuthTime
        });
        var secondAccess = Decode(second.AccessToken);
        var secondId = Decode(second.IdToken);
        var secondJti = GetString(secondAccess.Payload, "jti");
        Assert.False(string.IsNullOrWhiteSpace(secondJti));
        Assert.NotEqual(accessJti, secondJti);
        Assert.NotEqual(result.AccessToken, second.AccessToken);
        Assert.NotEqual(result.IdToken, second.IdToken);
        Assert.Null(secondId.Payload["nonce"]);
        Assert.Equal(
            CryptoHelpers.ComputeAtHash(second.AccessToken),
            GetString(secondId.Payload, "at_hash"));

        // Lifetime follows Auth:AccessTokenLifetimeMinutes.
        var shortOptions = CreateOptions(15);
        var shortService = new JwtTokenService(shortOptions, timeProvider);
        var shortResult = shortService.IssueTokens(request);
        Assert.Equal(900, shortResult.ExpiresIn);
        var shortAccess = Decode(shortResult.AccessToken);
        var shortId = Decode(shortResult.IdToken);
        Assert.Equal(nowSeconds + 900, GetLong(shortAccess.Payload, "exp"));
        Assert.Equal(nowSeconds + 900, GetLong(shortId.Payload, "exp"));
    }

    private static IamOptions CreateOptions(int accessTokenLifetimeMinutes)
    {
        return new IamOptions
        {
            Database = new DatabaseOptions { Path = "data/test-nexus-iam.db" },
            Auth = new AuthOptions
            {
                SessionLifetimeMinutes = 480,
                AccessTokenLifetimeMinutes = accessTokenLifetimeMinutes,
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
                    new OAuthClientOptions { ClientId = "iam-admin", Name = "IAM 管理后台" }
                },
                RedirectWhitelist = new Dictionary<string, List<string>>
                {
                    ["iam-admin"] = new List<string> { "http://localhost:5666/" }
                }
            }
        };
    }

    private static void AssertNoSensitiveClaims(JsonObject payload)
    {
        var forbidden = new[]
        {
            "role", "roles", "password", "password_hash", "passwordHash",
            "is_admin", "isAdmin", "admin"
        };
        foreach (var property in payload)
        {
            Assert.DoesNotContain(
                property.Key,
                forbidden,
                StringComparer.OrdinalIgnoreCase);
        }
    }

    private static (JsonObject Header, JsonObject Payload) Decode(string token)
    {
        var parts = token.Split('.');
        Assert.Equal(3, parts.Length);
        var header = JsonNode.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[0])))!.AsObject();
        var payload = JsonNode.Parse(Encoding.UTF8.GetString(Base64UrlDecode(parts[1])))!.AsObject();
        return (header, payload);
    }

    private static bool VerifySignature(string token, string signingKey)
    {
        var parts = token.Split('.');
        if (parts.Length != 3)
        {
            return false;
        }

        var signedData = Encoding.ASCII.GetBytes(parts[0] + "." + parts[1]);
        var expectedSignature = HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingKey), signedData);
        return expectedSignature.SequenceEqual(Base64UrlDecode(parts[2]));
    }

    private static string GetString(JsonObject json, string name)
    {
        Assert.True(json.ContainsKey(name), $"missing claim '{name}'");
        return json[name]!.GetValue<string>();
    }

    private static long GetLong(JsonObject json, string name)
    {
        Assert.True(json.ContainsKey(name), $"missing claim '{name}'");
        return long.Parse(json[name]!.ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture);
    }

    private static List<string> GetAudiences(JsonObject payload)
    {
        Assert.True(payload.ContainsKey("aud"), "missing claim 'aud'");
        var node = payload["aud"];
        if (node is JsonArray array)
        {
            return array.Select(item => item!.GetValue<string>()).ToList();
        }

        return new List<string> { node!.GetValue<string>() };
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
