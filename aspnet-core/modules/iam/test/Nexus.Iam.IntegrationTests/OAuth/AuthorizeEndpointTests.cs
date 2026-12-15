using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.Entities;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.OAuth;

public class AuthorizeEndpointTests
{
    [Fact]
    public async Task Authorize_WithoutValidSession_RedirectsToSsoLoginWithEncodedReturnToAndNoCode()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await host.QueryAsync(db =>
            db.Users.AsNoTracking().SingleAsync(
                user => user.Username == AuthFlowHelper.DefaultUsername));

        var now = DateTime.UtcNow;
        var expiredToken = "expired-authorize-session-" + Guid.NewGuid().ToString("N");
        var revokedToken = "revoked-authorize-session-" + Guid.NewGuid().ToString("N");
        var unknownToken = "unknown-authorize-session-" + Guid.NewGuid().ToString("N");

        await host.ExecuteAsync(async db =>
        {
            db.Sessions.Add(new SsoSession(
                Guid.NewGuid(),
                admin.Id,
                CryptoHelpers.Sha256Hex(expiredToken),
                now.AddMinutes(-1),
                revokedAt: null,
                createdAt: now.AddMinutes(-30)));
            db.Sessions.Add(new SsoSession(
                Guid.NewGuid(),
                admin.Id,
                CryptoHelpers.Sha256Hex(revokedToken),
                now.AddMinutes(30),
                revokedAt: now.AddMinutes(-5),
                createdAt: now.AddMinutes(-10)));
            await db.SaveChangesAsync();
        });

        var parameters = CreateValidParameters();

        var scenarios = new (string Label, string? CookieHeader)[]
        {
            ("无 Cookie", null),
            ("过期会话", $"{AuthFlowHelper.DefaultCookieName}={expiredToken}"),
            ("撤销会话", $"{AuthFlowHelper.DefaultCookieName}={revokedToken}"),
            ("未知会话令牌", $"{AuthFlowHelper.DefaultCookieName}={unknownToken}")
        };

        using var client = AuthFlowHelper.CreateNoCookieClient(host);

        foreach (var scenario in scenarios)
        {
            using var response = await SendAuthorizeAsync(
                client,
                parameters,
                scenario.CookieHeader);

            Assert.True(
                response.StatusCode == HttpStatusCode.Redirect,
                $"{scenario.Label}: 预期 302，实际 {(int)response.StatusCode}");
            Assert.True(
                AuthFlowHelper.HasNoStoreCacheControl(response),
                $"{scenario.Label}: 授权端点响应必须设置 Cache-Control: no-store");

            var location = response.Headers.Location;
            Assert.NotNull(location);
            Assert.True(location!.IsAbsoluteUri, $"{scenario.Label}: Location 必须是绝对 URL");

            var locationUrl = location.AbsoluteUri;
            Assert.True(
                locationUrl.StartsWith(AuthFlowHelper.DefaultSsoLoginUrl, StringComparison.Ordinal),
                $"{scenario.Label}: 预期跳转到 SSO 登录页 {AuthFlowHelper.DefaultSsoLoginUrl}，实际 {locationUrl}");

            var loginQuery = AuthFlowHelper.ParseQueryString(locationUrl);
            Assert.False(
                loginQuery.ContainsKey("code"),
                $"{scenario.Label}: 跳转登录页不得携带授权码");
            Assert.False(
                loginQuery.ContainsKey("access_token") || loginQuery.ContainsKey("id_token"),
                $"{scenario.Label}: 跳转登录页不得携带令牌");
            Assert.True(
                loginQuery.TryGetValue("return_to", out var returnTo),
                $"{scenario.Label}: 跳转 SSO 登录页必须携带 return_to，实际 {locationUrl}");
            Assert.False(string.IsNullOrWhiteSpace(returnTo));
            Assert.True(
                Uri.TryCreate(returnTo, UriKind.Absolute, out var returnToUri),
                $"{scenario.Label}: return_to 必须为绝对 URL，实际 {returnTo}");
            Assert.Equal(AuthFlowHelper.AuthorizePath, returnToUri!.AbsolutePath);
            Assert.True(
                returnToUri.Scheme == Uri.UriSchemeHttp || returnToUri.Scheme == Uri.UriSchemeHttps,
                $"{scenario.Label}: return_to 必须为 http/https URL，实际 {returnTo}");

            var returnToQuery = AuthFlowHelper.ParseQueryString(returnToUri.AbsoluteUri);
            Assert.Equal(parameters.Count, returnToQuery.Count);
            foreach (var parameter in parameters)
            {
                Assert.True(
                    returnToQuery.TryGetValue(parameter.Key, out var value),
                    $"{scenario.Label}: return_to 缺少参数 {parameter.Key}");
                Assert.True(
                    string.Equals(parameter.Value, value, StringComparison.Ordinal),
                    $"{scenario.Label}: return_to 参数 {parameter.Key} 不一致，预期 {parameter.Value}，实际 {value}");
            }

            var codes = await host.QueryAsync(db =>
                db.AuthorizationCodes.AsNoTracking().ToListAsync());
            Assert.True(
                codes.Count == 0,
                $"{scenario.Label}: 无有效会话时不得创建授权码记录，实际 {codes.Count} 条");
        }
    }

    [Fact]
    public async Task Authorize_WithValidSession_IssuesHashedBoundCodeAndRedirectsWithCodeAndState()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await host.QueryAsync(db =>
            db.Users.AsNoTracking().SingleAsync(
                user => user.Username == AuthFlowHelper.DefaultUsername));

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await LoginAndGetSessionTokenAsync(client);

        var sessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        var session = Assert.Single(sessions);
        Assert.Equal(admin.Id, session.UserId);
        Assert.True(
            AuthFlowHelper.IsSha256HashOf(sessionToken, session.TokenHash),
            "登录 Cookie 对应的会话必须存在于数据库");

        var verifier = AuthFlowHelper.CreateCodeVerifier();
        var challenge = AuthFlowHelper.ComputeCodeChallenge(verifier);
        var state = "state-" + Guid.NewGuid().ToString("N");
        var nonce = "nonce-" + Guid.NewGuid().ToString("N");
        const string scope = "openid profile";
        const string redirectUri = AuthFlowHelper.DefaultRedirectUri;

        var parameters = new List<KeyValuePair<string, string?>>
        {
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", "iam-admin"),
            new KeyValuePair<string, string?>("redirect_uri", redirectUri),
            new KeyValuePair<string, string?>("state", state),
            new KeyValuePair<string, string?>("code_challenge", challenge),
            new KeyValuePair<string, string?>("code_challenge_method", "S256"),
            new KeyValuePair<string, string?>("nonce", nonce),
            new KeyValuePair<string, string?>("scope", scope)
        };

        var beforeRequest = DateTime.UtcNow;
        using var response = await SendAuthorizeAsync(
            client,
            parameters,
            $"{AuthFlowHelper.DefaultCookieName}={sessionToken}");
        var afterRequest = DateTime.UtcNow;

        Assert.True(
            response.StatusCode == HttpStatusCode.Redirect,
            $"有效会话授权请求预期 302，实际 {(int)response.StatusCode}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            "授权端点响应必须设置 Cache-Control: no-store");

        var location = response.Headers.Location;
        Assert.NotNull(location);
        Assert.True(location!.IsAbsoluteUri, "回跳地址必须为绝对 URL");
        Assert.Equal(AuthFlowHelper.DefaultRedirectUri, location.GetLeftPart(UriPartial.Authority) + "/");
        Assert.Equal("http", location.Scheme);
        Assert.Equal("localhost", location.Host);
        Assert.Equal(5666, location.Port);
        Assert.Equal("/", location.AbsolutePath);
        Assert.Equal(string.Empty, location.Fragment);

        var callbackQuery = AuthFlowHelper.ParseQueryString(location.AbsoluteUri);
        Assert.True(callbackQuery.TryGetValue("code", out var code), "回跳地址必须包含 code");
        Assert.False(string.IsNullOrWhiteSpace(code));
        Assert.True(callbackQuery.TryGetValue("state", out var callbackState), "回跳地址必须包含 state");
        Assert.Equal(state, callbackState);

        Assert.False(
            callbackQuery.ContainsKey("access_token") || callbackQuery.ContainsKey("id_token"),
            "授权回跳 URL 不得包含 access_token/id_token");
        Assert.DoesNotContain("access_token", location.AbsoluteUri, StringComparison.Ordinal);
        Assert.DoesNotContain("id_token", location.AbsoluteUri, StringComparison.Ordinal);

        var codes = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().ToListAsync());
        var record = Assert.Single(codes);

        Assert.NotEqual(code, record.CodeHash);
        Assert.True(
            AuthFlowHelper.IsSha256HashOf(code, record.CodeHash),
            "授权码记录必须只保存授权码的 SHA-256 哈希");
        Assert.Equal("iam-admin", record.ClientId);
        Assert.Equal(admin.Id, record.UserId);
        Assert.Equal(session.Id, record.SessionId);
        Assert.Equal(redirectUri, record.RedirectUri);
        Assert.Equal(challenge, record.CodeChallenge);
        Assert.Equal("S256", record.CodeChallengeMethod);
        Assert.Equal(scope, record.Scope);
        Assert.Equal(nonce, record.Nonce);
        Assert.Null(record.ConsumedAt);
        Assert.InRange(
            (record.ExpiresAt - record.CreatedAt).TotalSeconds,
            58.0,
            62.0);
        Assert.InRange(
            record.CreatedAt,
            beforeRequest.AddSeconds(-5),
            afterRequest.AddSeconds(5));
    }

    [Fact]
    public async Task Authorize_InvalidClientRedirectOrParameters_ReturnsOAuthErrorWithoutCode()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await LoginAndGetSessionTokenAsync(client);
        var cookieHeader = $"{AuthFlowHelper.DefaultCookieName}={sessionToken}";

        var validChallenge = AuthFlowHelper.ComputeCodeChallenge(
            AuthFlowHelper.CreateCodeVerifier());

        var invalidCases = new List<(
            string Label,
            Action<List<KeyValuePair<string, string?>>> Mutate,
            string[] ExpectedErrors)>
        {
            (
                "response_type 非法",
                p => SetParameter(p, "response_type", "token"),
                new[] { OAuthErrorCodes.UnsupportedResponseType, OAuthErrorCodes.InvalidRequest }),
            (
                "缺少 response_type",
                p => SetParameter(p, "response_type", null),
                new[] { OAuthErrorCodes.UnsupportedResponseType, OAuthErrorCodes.InvalidRequest }),
            (
                "未注册 client",
                p => SetParameter(p, "client_id", "unknown-client"),
                new[] { OAuthErrorCodes.InvalidClient }),
            (
                "缺少 client_id",
                p => SetParameter(p, "client_id", null),
                new[] { OAuthErrorCodes.InvalidClient, OAuthErrorCodes.InvalidRequest }),
            (
                "非白名单 redirect_uri",
                p => SetParameter(p, "redirect_uri", "http://evil.example.com/callback"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "缺少 redirect_uri",
                p => SetParameter(p, "redirect_uri", null),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "近似 redirect_uri 无尾斜杠",
                p => SetParameter(p, "redirect_uri", "http://localhost:5666"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "近似 redirect_uri 不同路径",
                p => SetParameter(p, "redirect_uri", "http://localhost:5666/callback"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 含 query",
                p => SetParameter(p, "redirect_uri", "http://localhost:5666/?extra=1"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 属于其他客户端白名单",
                p => SetParameter(p, "redirect_uri", "http://localhost:5667/"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 含 userinfo",
                p => SetParameter(p, "redirect_uri", "http://user:pass@localhost:5666/"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 含 fragment",
                p => SetParameter(p, "redirect_uri", "http://localhost:5666/#frag"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 非 http(s)",
                p => SetParameter(p, "redirect_uri", "ftp://localhost:5666/"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 相对路径",
                p => SetParameter(p, "redirect_uri", "/callback"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "redirect_uri 大小写不同非精确匹配",
                p => SetParameter(p, "redirect_uri", "HTTP://LOCALHOST:5666/"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "缺少 state",
                p => SetParameter(p, "state", null),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "空 state",
                p => SetParameter(p, "state", string.Empty),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "state 超过 512 字符",
                p => SetParameter(p, "state", new string('s', 513)),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "缺少 code_challenge",
                p => SetParameter(p, "code_challenge", null),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "code_challenge 过短",
                p => SetParameter(p, "code_challenge", new string('a', 42)),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "code_challenge 过长",
                p => SetParameter(p, "code_challenge", new string('a', 129)),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "code_challenge 非 base64url",
                p => SetParameter(p, "code_challenge", new string('a', 42) + "+"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "缺少 code_challenge_method",
                p => SetParameter(p, "code_challenge_method", null),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "code_challenge_method 非 S256",
                p => SetParameter(p, "code_challenge_method", "plain"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "code_challenge_method 小写 s256",
                p => SetParameter(p, "code_challenge_method", "s256"),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "空 nonce",
                p => SetParameter(p, "nonce", string.Empty),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "nonce 超过 512 字符",
                p => SetParameter(p, "nonce", new string('n', 513)),
                new[] { OAuthErrorCodes.InvalidRequest }),
            (
                "scope 包含未允许范围",
                p => SetParameter(p, "scope", "openid admin"),
                new[] { OAuthErrorCodes.InvalidScope }),
            (
                "scope 全部未允许",
                p => SetParameter(p, "scope", "email"),
                new[] { OAuthErrorCodes.InvalidScope })
        };

        foreach (var item in invalidCases)
        {
            var parameters = CreateValidParameters();
            SetParameter(parameters, "code_challenge", validChallenge);
            item.Mutate(parameters);

            using var response = await SendAuthorizeAsync(client, parameters, cookieHeader);
            await AssertOAuthErrorAsync(response, item.Label, item.ExpectedErrors);
        }

        var codesAfterInvalidParameters = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().ToListAsync());
        Assert.True(
            codesAfterInvalidParameters.Count == 0,
            $"非法授权请求不得创建授权码记录，实际 {codesAfterInvalidParameters.Count} 条");

        // A disabled user's session is not an active SSO session. Per design §6.4
        // it must be rejected without issuing a code or redirecting to redirect_uri.
        var disabledUser = TestDataFactory.CreateUser(
            username: "authorize-disabled-user",
            displayName: "禁用授权用户",
            enabled: false);
        await host.ExecuteAsync(async db =>
        {
            db.Users.Add(disabledUser);
            await db.SaveChangesAsync();
        });

        var disabledToken = "disabled-authorize-session-" + Guid.NewGuid().ToString("N");
        await host.ExecuteAsync(async db =>
        {
            db.Sessions.Add(new SsoSession(
                Guid.NewGuid(),
                disabledUser.Id,
                CryptoHelpers.Sha256Hex(disabledToken),
                DateTime.UtcNow.AddMinutes(30),
                revokedAt: null,
                createdAt: DateTime.UtcNow));
            await db.SaveChangesAsync();
        });

        var disabledParameters = CreateValidParameters();
        SetParameter(
            disabledParameters,
            "code_challenge",
            AuthFlowHelper.ComputeCodeChallenge(AuthFlowHelper.CreateCodeVerifier()));

        using var disabledResponse = await SendAuthorizeAsync(
            client,
            disabledParameters,
            $"{AuthFlowHelper.DefaultCookieName}={disabledToken}");
        var disabledBody = await disabledResponse.Content.ReadAsStringAsync();

        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(disabledResponse),
            "已禁用用户会话的授权响应必须设置 Cache-Control: no-store");
        Assert.True(
            disabledResponse.StatusCode == HttpStatusCode.Redirect
                || disabledResponse.StatusCode == HttpStatusCode.BadRequest,
            $"已禁用用户会话应被拒绝（302 登录页或 400 OAuth 错误），实际 {(int)disabledResponse.StatusCode}，响应体: {disabledBody}");

        if (disabledResponse.StatusCode == HttpStatusCode.BadRequest)
        {
            using var document = JsonDocument.Parse(disabledBody);
            var root = document.RootElement;
            Assert.True(root.TryGetProperty("error", out var errorProperty));
            Assert.False(string.IsNullOrWhiteSpace(errorProperty.GetString()));
            Assert.Null(disabledResponse.Headers.Location);
        }
        else
        {
            var location = disabledResponse.Headers.Location;
            Assert.NotNull(location);
            Assert.True(
                location!.AbsoluteUri.StartsWith(
                    AuthFlowHelper.DefaultSsoLoginUrl,
                    StringComparison.Ordinal),
                $"已禁用用户会话应跳转到 SSO 登录页，实际 {location.AbsoluteUri}");
            var loginQuery = AuthFlowHelper.ParseQueryString(location.AbsoluteUri);
            Assert.False(loginQuery.ContainsKey("code"));
            Assert.False(
                string.Equals(
                    location.GetLeftPart(UriPartial.Authority) + "/",
                    AuthFlowHelper.DefaultRedirectUri,
                    StringComparison.Ordinal),
                "已禁用用户会话不得跳转到客户端 redirect_uri");
        }

        var codesAfterDisabledSession = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().ToListAsync());
        Assert.True(
            codesAfterDisabledSession.Count == 0,
            $"已禁用用户会话不得创建授权码记录，实际 {codesAfterDisabledSession.Count} 条");
    }

    private static async Task<string> LoginAndGetSessionTokenAsync(HttpClient client)
    {
        using var loginResponse = await AuthFlowHelper.PostLoginAsync(
            client,
            AuthFlowHelper.DefaultUsername,
            AuthFlowHelper.DefaultPassword,
            AuthFlowHelper.CreateAuthorizeReturnTo());
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var cookies = AuthFlowHelper.ParseSetCookies(loginResponse);
        var sessionCookie = AuthFlowHelper.FindCookie(
            cookies,
            AuthFlowHelper.DefaultCookieName);
        Assert.NotNull(sessionCookie);
        Assert.False(string.IsNullOrEmpty(sessionCookie!.Value));
        return sessionCookie.Value;
    }

    private static List<KeyValuePair<string, string?>> CreateValidParameters()
    {
        var verifier = AuthFlowHelper.CreateCodeVerifier();
        return new List<KeyValuePair<string, string?>>
        {
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", "iam-admin"),
            new KeyValuePair<string, string?>("redirect_uri", AuthFlowHelper.DefaultRedirectUri),
            new KeyValuePair<string, string?>("state", "state-" + Guid.NewGuid().ToString("N")),
            new KeyValuePair<string, string?>("code_challenge", AuthFlowHelper.ComputeCodeChallenge(verifier)),
            new KeyValuePair<string, string?>("code_challenge_method", "S256"),
            new KeyValuePair<string, string?>("nonce", "nonce-" + Guid.NewGuid().ToString("N")),
            new KeyValuePair<string, string?>("scope", "openid profile")
        };
    }

    private static void SetParameter(
        List<KeyValuePair<string, string?>> parameters,
        string key,
        string? value)
    {
        var index = parameters.FindIndex(
            pair => string.Equals(pair.Key, key, StringComparison.Ordinal));
        if (value is null)
        {
            if (index >= 0)
            {
                parameters.RemoveAt(index);
            }

            return;
        }

        if (index >= 0)
        {
            parameters[index] = new KeyValuePair<string, string?>(key, value);
        }
        else
        {
            parameters.Add(new KeyValuePair<string, string?>(key, value));
        }
    }

    private static async Task<HttpResponseMessage> SendAuthorizeAsync(
        HttpClient client,
        List<KeyValuePair<string, string?>> parameters,
        string? cookieHeader)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            AuthFlowHelper.BuildAuthorizeUrl(parameters));
        if (!string.IsNullOrEmpty(cookieHeader))
        {
            request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        }

        return await client.SendAsync(request);
    }

    private static async Task AssertOAuthErrorAsync(
        HttpResponseMessage response,
        string label,
        string[] expectedErrors)
    {
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"{label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 授权端点错误响应必须设置 Cache-Control: no-store");
        Assert.Null(response.Headers.Location);
        Assert.Equal(
            "application/json",
            response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);

        Assert.True(
            root.TryGetProperty("error", out var errorProperty),
            $"{label}: OAuth 错误响应缺少 error 字段，响应体: {body}");
        var error = errorProperty.GetString();
        Assert.False(
            string.IsNullOrWhiteSpace(error),
            $"{label}: OAuth 错误响应 error 不能为空，响应体: {body}");
        Assert.True(
            expectedErrors.Contains(error!, StringComparer.Ordinal),
            $"{label}: 预期 error 为 [{string.Join(", ", expectedErrors)}]，实际 {error}，响应体: {body}");

        Assert.True(
            root.TryGetProperty("error_description", out var descriptionProperty),
            $"{label}: OAuth 错误响应缺少 error_description 字段，响应体: {body}");
        Assert.Equal(JsonValueKind.String, descriptionProperty.ValueKind);
        Assert.False(
            string.IsNullOrWhiteSpace(descriptionProperty.GetString()),
            $"{label}: OAuth 错误响应 error_description 不能为空，响应体: {body}");
    }
}
