using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;

namespace Nexus.Iam.IntegrationTests.Support;

internal static class AuthFlowHelper
{
    public const string DefaultUsername = "admin";
    public const string DefaultPassword = "Admin@123456";
    public const string DefaultCookieName = "nexus_iam_session";
    public const string DefaultIssuer = "http://localhost:5000";
    public const string AuthorizePath = "/api/oauth/authorize";
    public const string TokenPath = "/api/oauth/token";
    public const string UserInfoPath = "/api/oauth/userinfo";
    public const string LogoutPath = "/api/auth/logout";
    public const string DefaultClientId = "iam-admin";
    public const string FileAdminClientId = "file-admin";
    public const string DefaultRedirectUri = "http://localhost:5666/";
    public const string FileAdminRedirectUri = "http://localhost:5667/";
    public const string DefaultSsoLoginUrl = "http://localhost:5668/login";
    public const string TestSigningKey = "integration-test-signing-key-0123456789abcdef";

    public static Dictionary<string, string?> CreateSettings(
        IReadOnlyDictionary<string, string?>? overrides = null)
    {
        var settings = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["Iam:Jwt:SigningKey"] = TestSigningKey
        };

        if (overrides is not null)
        {
            foreach (var pair in overrides)
            {
                settings[pair.Key] = pair.Value;
            }
        }

        return settings;
    }

    public static string CreateCodeVerifier(int byteCount = 32)
    {
        return Base64UrlEncode(RandomNumberGenerator.GetBytes(byteCount));
    }

    public static string ComputeCodeChallenge(string verifier)
    {
        var digest = SHA256.HashData(Encoding.ASCII.GetBytes(verifier));
        return Base64UrlEncode(digest);
    }

    public static string Base64UrlEncode(byte[] bytes)
    {
        return Convert.ToBase64String(bytes)
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    public static string CreateAuthorizeReturnTo(
        string clientId = "iam-admin",
        string state = "integration-state",
        string? issuer = null)
    {
        var baseUri = issuer ?? DefaultIssuer;
        return $"{baseUri.TrimEnd('/')}{AuthorizePath}"
            + $"?response_type=code&client_id={Uri.EscapeDataString(clientId)}"
            + $"&state={Uri.EscapeDataString(state)}";
    }

    public static string BuildAuthorizeUrl(
        IEnumerable<KeyValuePair<string, string?>> parameters,
        string? issuer = null)
    {
        var baseUri = (issuer ?? DefaultIssuer).TrimEnd('/');
        var query = string.Join(
            "&",
            parameters
                .Where(pair => pair.Value is not null)
                .Select(pair =>
                    $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value!)}"));

        return query.Length == 0
            ? $"{baseUri}{AuthorizePath}"
            : $"{baseUri}{AuthorizePath}?{query}";
    }

    public static Dictionary<string, string> ParseQueryString(string url)
    {
        var uri = new Uri(url, UriKind.Absolute);
        var result = new Dictionary<string, string>(StringComparer.Ordinal);
        var query = uri.Query;
        if (query.StartsWith('?'))
        {
            query = query[1..];
        }

        foreach (var segment in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = segment.IndexOf('=');
            var rawKey = separator >= 0 ? segment[..separator] : segment;
            var rawValue = separator >= 0 ? segment[(separator + 1)..] : string.Empty;
            var key = Uri.UnescapeDataString(rawKey.Replace('+', ' '));
            var value = Uri.UnescapeDataString(rawValue.Replace('+', ' '));
            result[key] = value;
        }

        return result;
    }

    public static HttpClient CreateNoCookieClient(IamTestHost host)
    {
        return host.Factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false
        });
    }

    public static async Task<HttpResponseMessage> PostLoginAsync(
        HttpClient client,
        string? username,
        string? password,
        string? returnTo,
        string? cookieHeader = null)
    {
        var payload = new Dictionary<string, object?>
        {
            ["username"] = username,
            ["password"] = password,
            ["returnTo"] = returnTo
        };

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/auth/login")
        {
            Content = new StringContent(
                JsonSerializer.Serialize(payload),
                Encoding.UTF8,
                "application/json")
        };

        if (!string.IsNullOrEmpty(cookieHeader))
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> PostLogoutAsync(
        HttpClient client,
        string? authorizationHeader = null,
        string? cookieHeader = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, LogoutPath);
        if (!string.IsNullOrEmpty(authorizationHeader))
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorizationHeader);
        }

        if (!string.IsNullOrEmpty(cookieHeader))
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        return await client.SendAsync(request);
    }

    public static bool HasNoStoreCacheControl(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Cache-Control", out var values))
        {
            return false;
        }

        return values
            .SelectMany(value => value.Split(','))
            .Select(value => value.Trim())
            .Any(value => string.Equals(value, "no-store", StringComparison.OrdinalIgnoreCase));
    }

    public static IReadOnlyList<SetCookieInfo> ParseSetCookies(HttpResponseMessage response)
    {
        var cookies = new List<SetCookieInfo>();
        if (!response.Headers.TryGetValues("Set-Cookie", out var values))
        {
            return cookies;
        }

        foreach (var headerValue in values)
        {
            var raw = headerValue.Trim();
            if (raw.Length == 0)
            {
                continue;
            }

            var segments = raw.Split(';');
            var first = segments[0];
            var separatorIndex = first.IndexOf('=');
            if (separatorIndex <= 0)
            {
                continue;
            }

            var info = new SetCookieInfo
            {
                Name = first[..separatorIndex].Trim(),
                Value = first[(separatorIndex + 1)..].Trim()
            };

            for (var index = 1; index < segments.Length; index++)
            {
                var segment = segments[index].Trim();
                if (segment.Length == 0)
                {
                    continue;
                }

                var equalsIndex = segment.IndexOf('=');
                var attributeName = equalsIndex >= 0
                    ? segment[..equalsIndex].Trim()
                    : segment;
                var attributeValue = equalsIndex >= 0
                    ? segment[(equalsIndex + 1)..].Trim()
                    : string.Empty;

                if (attributeName.Equals("HttpOnly", StringComparison.OrdinalIgnoreCase))
                {
                    info.HttpOnly = true;
                }
                else if (attributeName.Equals("Secure", StringComparison.OrdinalIgnoreCase))
                {
                    info.Secure = true;
                }
                else if (attributeName.Equals("Path", StringComparison.OrdinalIgnoreCase))
                {
                    info.Path = attributeValue;
                }
                else if (attributeName.Equals("SameSite", StringComparison.OrdinalIgnoreCase))
                {
                    info.SameSite = attributeValue;
                }
                else if (attributeName.Equals("Max-Age", StringComparison.OrdinalIgnoreCase)
                    && long.TryParse(
                        attributeValue,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var maxAgeSeconds))
                {
                    info.MaxAgeSeconds = maxAgeSeconds;
                }
                else if (attributeName.Equals("Expires", StringComparison.OrdinalIgnoreCase)
                    && DateTimeOffset.TryParse(
                        attributeValue,
                        CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
                        out var expires))
                {
                    info.Expires = expires;
                }
            }

            cookies.Add(info);
        }

        return cookies;
    }

    public static SetCookieInfo? FindCookie(IReadOnlyList<SetCookieInfo> cookies, string name)
    {
        return cookies.FirstOrDefault(
            cookie => string.Equals(cookie.Name, name, StringComparison.Ordinal));
    }

    public static double? GetCookieLifetimeMinutes(SetCookieInfo cookie, DateTimeOffset now)
    {
        if (cookie.MaxAgeSeconds.HasValue)
        {
            return cookie.MaxAgeSeconds.Value / 60.0;
        }

        if (cookie.Expires.HasValue)
        {
            return (cookie.Expires.Value - now).TotalMinutes;
        }

        return null;
    }

    public static bool IsSha256HashOf(string rawToken, string? storedHash)
    {
        if (string.IsNullOrWhiteSpace(rawToken) || string.IsNullOrWhiteSpace(storedHash))
        {
            return false;
        }

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        var hex = Convert.ToHexString(digest);
        var base64 = Convert.ToBase64String(digest);
        var base64Url = base64
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        return string.Equals(storedHash, hex, StringComparison.OrdinalIgnoreCase)
            || string.Equals(storedHash, base64, StringComparison.Ordinal)
            || string.Equals(storedHash, base64Url, StringComparison.Ordinal);
    }

    public static async Task<string> LoginAndGetSessionTokenAsync(
        HttpClient client,
        string username = DefaultUsername,
        string password = DefaultPassword,
        string? returnTo = null,
        string cookieName = DefaultCookieName)
    {
        using var response = await PostLoginAsync(
            client,
            username,
            password,
            returnTo ?? CreateAuthorizeReturnTo());
        if (response.StatusCode != HttpStatusCode.OK)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"login failed: expected 200, got {(int)response.StatusCode}: {body}");
        }

        var sessionCookie = FindCookie(ParseSetCookies(response), cookieName);
        if (sessionCookie is null || string.IsNullOrWhiteSpace(sessionCookie.Value))
        {
            throw new InvalidOperationException("login response missing session cookie");
        }

        return sessionCookie.Value;
    }

    public static async Task<AuthorizationCodeResult> IssueAuthorizationCodeAsync(
        HttpClient client,
        string sessionToken,
        string clientId = DefaultClientId,
        string redirectUri = DefaultRedirectUri,
        string? state = null,
        string? nonce = null,
        string scope = "openid profile",
        string? codeVerifier = null,
        string? codeChallengeMethod = "S256")
    {
        var verifier = codeVerifier ?? CreateCodeVerifier();
        var challenge = ComputeCodeChallenge(verifier);
        var effectiveState = state ?? "state-" + Guid.NewGuid().ToString("N");
        var parameters = new List<KeyValuePair<string, string?>>
        {
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", clientId),
            new KeyValuePair<string, string?>("redirect_uri", redirectUri),
            new KeyValuePair<string, string?>("state", effectiveState),
            new KeyValuePair<string, string?>("code_challenge", challenge),
            new KeyValuePair<string, string?>("code_challenge_method", codeChallengeMethod ?? "S256"),
            new KeyValuePair<string, string?>("scope", scope)
        };

        if (nonce is not null)
        {
            parameters.Add(new KeyValuePair<string, string?>("nonce", nonce));
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            BuildAuthorizeUrl(parameters));
        request.Headers.TryAddWithoutValidation(
            "Cookie",
            $"{DefaultCookieName}={sessionToken}");
        using var response = await client.SendAsync(request);
        if (response.StatusCode != HttpStatusCode.Redirect)
        {
            var body = await response.Content.ReadAsStringAsync();
            throw new InvalidOperationException(
                $"authorize failed: expected 302, got {(int)response.StatusCode}: {body}");
        }

        var location = response.Headers.Location
            ?? throw new InvalidOperationException("authorize response missing Location header");
        var callbackQuery = ParseQueryString(location.AbsoluteUri);
        if (!callbackQuery.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
        {
            throw new InvalidOperationException(
                "authorize redirect missing code: " + location.AbsoluteUri);
        }

        if (!callbackQuery.TryGetValue("state", out var returnedState)
            || !string.Equals(returnedState, effectiveState, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "authorize redirect state mismatch: " + location.AbsoluteUri);
        }

        return new AuthorizationCodeResult
        {
            ClientId = clientId,
            RedirectUri = redirectUri,
            State = effectiveState,
            Nonce = nonce,
            Scope = scope,
            CodeVerifier = verifier,
            CodeChallenge = challenge,
            Code = code,
            AuthorizeLocation = location.AbsoluteUri
        };
    }

    public static List<KeyValuePair<string, string?>> CreateTokenForm(
        string code,
        string redirectUri,
        string clientId,
        string codeVerifier,
        string grantType = "authorization_code")
    {
        return new List<KeyValuePair<string, string?>>
        {
            new KeyValuePair<string, string?>("grant_type", grantType),
            new KeyValuePair<string, string?>("code", code),
            new KeyValuePair<string, string?>("redirect_uri", redirectUri),
            new KeyValuePair<string, string?>("client_id", clientId),
            new KeyValuePair<string, string?>("code_verifier", codeVerifier)
        };
    }

    public static List<KeyValuePair<string, string?>> CreateTokenForm(
        AuthorizationCodeResult authorizationCode)
    {
        return CreateTokenForm(
            authorizationCode.Code,
            authorizationCode.RedirectUri,
            authorizationCode.ClientId,
            authorizationCode.CodeVerifier);
    }

    public static void SetField(
        List<KeyValuePair<string, string?>> fields,
        string key,
        string? value)
    {
        var index = fields.FindIndex(
            pair => string.Equals(pair.Key, key, StringComparison.Ordinal));
        if (value is null)
        {
            if (index >= 0)
            {
                fields.RemoveAt(index);
            }

            return;
        }

        if (index >= 0)
        {
            fields[index] = new KeyValuePair<string, string?>(key, value);
        }
        else
        {
            fields.Add(new KeyValuePair<string, string?>(key, value));
        }
    }

    public static async Task<HttpResponseMessage> PostTokenAsync(
        HttpClient client,
        IEnumerable<KeyValuePair<string, string?>> fields)
    {
        var pairs = fields
            .Where(pair => pair.Value is not null)
            .Select(pair => new KeyValuePair<string, string>(pair.Key, pair.Value!))
            .ToList();
        var content = new FormUrlEncodedContent(pairs);
        using var request = new HttpRequestMessage(HttpMethod.Post, TokenPath)
        {
            Content = content
        };

        return await client.SendAsync(request);
    }

    public static async Task<HttpResponseMessage> GetUserInfoAsync(
        HttpClient client,
        string? authorizationHeader = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UserInfoPath);
        if (authorizationHeader is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorizationHeader);
        }

        return await client.SendAsync(request);
    }

    public static async Task<TokenExchangeResult> ExchangeAuthorizationCodeAsync(
        HttpClient client,
        AuthorizationCodeResult authorizationCode)
    {
        using var response = await PostTokenAsync(client, CreateTokenForm(authorizationCode));
        var body = await response.Content.ReadAsStringAsync();
        if (response.StatusCode != HttpStatusCode.OK)
        {
            throw new InvalidOperationException(
                $"token exchange failed: expected 200, got {(int)response.StatusCode}: {body}");
        }

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement.Clone();
        var accessToken = root.TryGetProperty("access_token", out var accessProperty)
            && accessProperty.ValueKind == JsonValueKind.String
                ? accessProperty.GetString()
                : null;
        var idToken = root.TryGetProperty("id_token", out var idProperty)
            && idProperty.ValueKind == JsonValueKind.String
                ? idProperty.GetString()
                : null;
        if (string.IsNullOrWhiteSpace(accessToken) || string.IsNullOrWhiteSpace(idToken))
        {
            throw new InvalidOperationException("token response missing access_token or id_token: " + body);
        }

        return new TokenExchangeResult
        {
            AccessToken = accessToken!,
            IdToken = idToken!,
            ResponseBody = body
        };
    }

    public static async Task<AuthorizationFlowResult> AuthorizeAndExchangeAsync(
        HttpClient client,
        string sessionToken,
        string clientId = DefaultClientId,
        string redirectUri = DefaultRedirectUri,
        string? nonce = null,
        string? codeVerifier = null)
    {
        var authorizationCode = await IssueAuthorizationCodeAsync(
            client,
            sessionToken,
            clientId,
            redirectUri,
            nonce: nonce,
            codeVerifier: codeVerifier);
        var tokens = await ExchangeAuthorizationCodeAsync(client, authorizationCode);
        return new AuthorizationFlowResult
        {
            AuthorizationCode = authorizationCode,
            Tokens = tokens
        };
    }

    public static ParsedJwt ParseJwt(string? token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("JWT is empty");
        }

        var parts = token!.Split('.');
        if (parts.Length != 3)
        {
            throw new InvalidOperationException("JWT must have three segments");
        }

        var headerBytes = Base64UrlDecode(parts[0]);
        var payloadBytes = Base64UrlDecode(parts[1]);
        var signature = Base64UrlDecode(parts[2]);
        using var headerDocument = JsonDocument.Parse(headerBytes);
        using var payloadDocument = JsonDocument.Parse(payloadBytes);
        if (headerDocument.RootElement.ValueKind != JsonValueKind.Object
            || payloadDocument.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException("JWT header and payload must be JSON objects");
        }

        return new ParsedJwt
        {
            Raw = token!,
            Header = headerDocument.RootElement.Clone(),
            Payload = payloadDocument.RootElement.Clone(),
            SigningInput = parts[0] + "." + parts[1],
            Signature = signature
        };
    }

    public static byte[] Base64UrlDecode(string value)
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
            case 1:
                throw new FormatException("Invalid base64url length");
        }

        return Convert.FromBase64String(text);
    }

    public static Dictionary<string, object?> CreateAccessTokenHeader(
        string alg = "HS256",
        string typ = "at+jwt")
    {
        return new Dictionary<string, object?>
        {
            ["alg"] = alg,
            ["typ"] = typ
        };
    }

    public static Dictionary<string, object?> CreateAccessTokenPayload(
        Guid userId,
        string clientId = DefaultClientId,
        Guid? sessionId = null,
        string? jti = null,
        int tokenVersion = 0,
        string scope = "openid profile",
        string? issuer = null,
        long? issuedAtSeconds = null,
        long lifetimeSeconds = 3600)
    {
        var now = issuedAtSeconds ?? DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        return new Dictionary<string, object?>
        {
            ["iss"] = issuer ?? DefaultIssuer,
            ["sub"] = userId.ToString(),
            ["aud"] = clientId,
            ["client_id"] = clientId,
            ["sid"] = (sessionId ?? Guid.NewGuid()).ToString(),
            ["jti"] = jti ?? Base64UrlEncode(RandomNumberGenerator.GetBytes(16)),
            ["iat"] = now,
            ["nbf"] = now,
            ["exp"] = now + lifetimeSeconds,
            ["scope"] = scope,
            ["ver"] = tokenVersion,
            ["token_use"] = "access"
        };
    }

    public static string CreateSignedJwt(
        IReadOnlyDictionary<string, object?> header,
        IReadOnlyDictionary<string, object?> payload,
        string signingKey,
        bool useSha512 = false)
    {
        var headerSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header));
        var payloadSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = Encoding.ASCII.GetBytes(headerSegment + "." + payloadSegment);
        var keyBytes = Encoding.UTF8.GetBytes(signingKey);
        var signature = useSha512
            ? HMACSHA512.HashData(keyBytes, signingInput)
            : HMACSHA256.HashData(keyBytes, signingInput);
        return headerSegment + "." + payloadSegment + "." + Base64UrlEncode(signature);
    }

    public static string CreateUnsignedJwt(
        IReadOnlyDictionary<string, object?> header,
        IReadOnlyDictionary<string, object?> payload)
    {
        var headerSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(header));
        var payloadSegment = Base64UrlEncode(JsonSerializer.SerializeToUtf8Bytes(payload));
        return headerSegment + "." + payloadSegment + ".";
    }

    public static string ComputeAtHash(string accessToken)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(accessToken));
        return Base64UrlEncode(digest.AsSpan(0, 16).ToArray());
    }

    public static string Sha256Hex(string value)
    {
        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(value));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }

    public static long ToUnixSeconds(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
        return new DateTimeOffset(utc).ToUnixTimeSeconds();
    }

    public static bool HasPragmaNoCache(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("Pragma", out var values))
        {
            return false;
        }

        return values
            .SelectMany(value => value.Split(','))
            .Select(value => value.Trim())
            .Any(value => string.Equals(value, "no-cache", StringComparison.OrdinalIgnoreCase));
    }

    public static bool HasInvalidTokenWwwAuthenticate(HttpResponseMessage response)
    {
        if (!response.Headers.TryGetValues("WWW-Authenticate", out var values))
        {
            return false;
        }

        return values.Any(value =>
            value.Contains("Bearer", StringComparison.OrdinalIgnoreCase)
            && value.Contains("error=\"invalid_token\"", StringComparison.OrdinalIgnoreCase));
    }
}

internal sealed class AuthorizationCodeResult
{
    public string ClientId { get; init; } = string.Empty;

    public string RedirectUri { get; init; } = string.Empty;

    public string State { get; init; } = string.Empty;

    public string? Nonce { get; init; }

    public string Scope { get; init; } = string.Empty;

    public string CodeVerifier { get; init; } = string.Empty;

    public string CodeChallenge { get; init; } = string.Empty;

    public string Code { get; init; } = string.Empty;

    public string AuthorizeLocation { get; init; } = string.Empty;
}

internal sealed class TokenExchangeResult
{
    public string AccessToken { get; init; } = string.Empty;

    public string IdToken { get; init; } = string.Empty;

    public string ResponseBody { get; init; } = string.Empty;
}

internal sealed class AuthorizationFlowResult
{
    public AuthorizationCodeResult AuthorizationCode { get; init; } = new();

    public TokenExchangeResult Tokens { get; init; } = new();
}

internal sealed class ParsedJwt
{
    public string Raw { get; init; } = string.Empty;

    public JsonElement Header { get; init; }

    public JsonElement Payload { get; init; }

    public string SigningInput { get; init; } = string.Empty;

    public byte[] Signature { get; init; } = Array.Empty<byte>();

    public bool VerifyHs256(string signingKey)
    {
        var expected = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(signingKey),
            Encoding.ASCII.GetBytes(SigningInput));
        return Signature.Length == expected.Length
            && CryptographicOperations.FixedTimeEquals(Signature, expected);
    }

    public string GetHeaderString(string name)
    {
        return GetRequiredString(Header, name);
    }

    public string GetRequiredString(string name)
    {
        return GetRequiredString(Payload, name);
    }

    public long GetRequiredLong(string name)
    {
        if (!Payload.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.Number
            || !property.TryGetInt64(out var value))
        {
            throw new InvalidOperationException(
                $"JWT payload missing numeric claim '{name}'");
        }

        return value;
    }

    public bool HasClaim(string name)
    {
        return Payload.TryGetProperty(name, out _);
    }

    public IReadOnlyList<string> GetAudiences()
    {
        if (!Payload.TryGetProperty("aud", out var aud))
        {
            return Array.Empty<string>();
        }

        if (aud.ValueKind == JsonValueKind.String)
        {
            var single = aud.GetString();
            return string.IsNullOrEmpty(single)
                ? Array.Empty<string>()
                : new[] { single };
        }

        if (aud.ValueKind == JsonValueKind.Array)
        {
            var list = new List<string>();
            foreach (var item in aud.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String
                    && item.GetString() is { Length: > 0 } value)
                {
                    list.Add(value);
                }
            }

            return list;
        }

        return Array.Empty<string>();
    }

    private static string GetRequiredString(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var property)
            || property.ValueKind != JsonValueKind.String)
        {
            throw new InvalidOperationException(
                $"JWT missing string claim '{name}'");
        }

        var value = property.GetString();
        if (value is null)
        {
            throw new InvalidOperationException(
                $"JWT claim '{name}' is null");
        }

        return value;
    }
}

internal sealed class SetCookieInfo
{
    public string Name { get; init; } = string.Empty;

    public string Value { get; init; } = string.Empty;

    public bool HttpOnly { get; set; }

    public bool Secure { get; set; }

    public string? Path { get; set; }

    public string? SameSite { get; set; }

    public long? MaxAgeSeconds { get; set; }

    public DateTimeOffset? Expires { get; set; }
}
