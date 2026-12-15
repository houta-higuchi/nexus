using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.Entities;
using Nexus.Iam.IntegrationTests.Support;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auth;

public class LogoutRevocationTests
{
    [Fact]
    public async Task Logout_RevokesCurrentJtiDeletesSessionExpiresCookie_AndTokenIsImmediatelyRejected()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var flow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var accessToken = flow.Tokens.AccessToken;
        var idToken = flow.Tokens.IdToken;
        var parsedAccessToken = AuthFlowHelper.ParseJwt(accessToken);
        var jti = parsedAccessToken.GetRequiredString("jti");
        var exp = parsedAccessToken.GetRequiredLong("exp");
        var sessionCookieHeader = $"{AuthFlowHelper.DefaultCookieName}={sessionToken}";

        // Preconditions: the token works and no revocation row exists yet.
        using (var beforeResponse = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + accessToken))
        {
            var beforeBody = await beforeResponse.Content.ReadAsStringAsync();
            Assert.True(
                beforeResponse.StatusCode == HttpStatusCode.OK,
                $"注销前 userinfo 应成功，实际 {(int)beforeResponse.StatusCode}: {beforeBody}");
        }

        var initialRevokedCount = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().CountAsync());
        Assert.Equal(0, initialRevokedCount);

        // Logout with both Bearer access token and SSO session cookie.
        using (var logoutResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + accessToken,
                   cookieHeader: sessionCookieHeader))
        {
            await AssertLogoutSuccessAsync(
                logoutResponse,
                "登出",
                accessToken,
                idToken,
                sessionToken,
                jti,
                admin.PasswordHash);

            var clearedCookie = AuthFlowHelper.FindCookie(
                AuthFlowHelper.ParseSetCookies(logoutResponse),
                AuthFlowHelper.DefaultCookieName);
            Assert.NotNull(clearedCookie);
            Assert.Equal(string.Empty, clearedCookie!.Value);
            Assert.True(
                clearedCookie.HttpOnly,
                "登出清除 Cookie 必须保留 HttpOnly 属性");
            Assert.Equal("/", clearedCookie.Path);
            Assert.True(
                string.Equals(clearedCookie.SameSite, "Lax", StringComparison.OrdinalIgnoreCase),
                $"登出清除 Cookie 的 SameSite 应为 Lax，实际 {clearedCookie.SameSite}");
            var cookieExpired =
                (clearedCookie.MaxAgeSeconds.HasValue && clearedCookie.MaxAgeSeconds.Value <= 0)
                || (clearedCookie.Expires.HasValue
                    && clearedCookie.Expires.Value <= DateTimeOffset.UtcNow);
            Assert.True(
                cookieExpired,
                "登出响应必须通过 Max-Age=0 或过去的 Expires 清除会话 Cookie");
        }

        // Session deleted or revoked in the database.
        var remainingSessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        var matchingSessions = remainingSessions
            .Where(item => AuthFlowHelper.IsSha256HashOf(sessionToken, item.TokenHash))
            .ToList();
        Assert.All(
            matchingSessions,
            item => Assert.False(
                item.IsActive(DateTime.UtcNow),
                "登出后 SSO 会话必须被删除或撤销"));

        // Revocation row stores SHA-256(jti), never the plaintext jti.
        var revokedRecords = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().ToListAsync());
        var revokedRecord = Assert.Single(
            revokedRecords,
            item => AuthFlowHelper.IsSha256HashOf(jti, item.JtiHash));
        Assert.NotEqual(jti, revokedRecord.JtiHash);
        Assert.DoesNotContain(
            jti,
            revokedRecord.JtiHash,
            StringComparison.OrdinalIgnoreCase);
        Assert.Equal(admin.Id, revokedRecord.UserId);
        Assert.Equal(AuthFlowHelper.DefaultClientId, revokedRecord.ClientId);
        Assert.InRange(
            AuthFlowHelper.ToUnixSeconds(revokedRecord.ExpiresAt),
            exp - 5,
            exp + 5);

        // The same access token is rejected immediately.
        using (var afterResponse = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + accessToken))
        {
            await AssertInvalidTokenUnauthorizedAsync(
                afterResponse,
                "登出后的访问令牌",
                accessToken,
                idToken,
                jti,
                admin.PasswordHash);
        }

        // The old session cookie no longer authorizes; authorize redirects to login.
        using (var authorizeResponse = await SendAuthorizeAsync(client, sessionCookieHeader))
        {
            var body = await authorizeResponse.Content.ReadAsStringAsync();
            Assert.True(
                authorizeResponse.StatusCode == HttpStatusCode.Redirect,
                $"注销后携带旧会话 Cookie 访问授权端点应重定向登录页，实际 {(int)authorizeResponse.StatusCode}: {body}");
            var location = authorizeResponse.Headers.Location;
            Assert.NotNull(location);
            var locationUrl = location!.AbsoluteUri;
            Assert.True(
                locationUrl.StartsWith(AuthFlowHelper.DefaultSsoLoginUrl, StringComparison.Ordinal),
                $"注销后应跳转 SSO 登录页 {AuthFlowHelper.DefaultSsoLoginUrl}，实际 {locationUrl}");
            var loginQuery = AuthFlowHelper.ParseQueryString(locationUrl);
            Assert.False(loginQuery.ContainsKey("code"), "跳转登录页不得携带授权码");
        }
    }

    [Fact]
    public async Task Logout_DoesNotRevokeOtherClientToken_NoSlo()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var sessionCookieHeader = $"{AuthFlowHelper.DefaultCookieName}={sessionToken}";

        var iamAdminFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            sessionToken,
            clientId: AuthFlowHelper.DefaultClientId,
            redirectUri: AuthFlowHelper.DefaultRedirectUri);
        var fileAdminFlow = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            sessionToken,
            clientId: AuthFlowHelper.FileAdminClientId,
            redirectUri: AuthFlowHelper.FileAdminRedirectUri);

        var iamAdminAccessToken = iamAdminFlow.Tokens.AccessToken;
        var fileAdminAccessToken = fileAdminFlow.Tokens.AccessToken;
        var iamAdminParsed = AuthFlowHelper.ParseJwt(iamAdminAccessToken);
        var fileAdminParsed = AuthFlowHelper.ParseJwt(fileAdminAccessToken);
        var iamAdminJti = iamAdminParsed.GetRequiredString("jti");
        var fileAdminJti = fileAdminParsed.GetRequiredString("jti");
        Assert.NotEqual(iamAdminJti, fileAdminJti);
        Assert.Equal(AuthFlowHelper.DefaultClientId, iamAdminParsed.GetRequiredString("client_id"));
        Assert.Equal(AuthFlowHelper.FileAdminClientId, fileAdminParsed.GetRequiredString("client_id"));

        // Both client tokens are valid before logout.
        using (var iamAdminBefore = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + iamAdminAccessToken))
        {
            var body = await iamAdminBefore.Content.ReadAsStringAsync();
            Assert.True(
                iamAdminBefore.StatusCode == HttpStatusCode.OK,
                $"注销前 iam-admin 令牌应有效，实际 {(int)iamAdminBefore.StatusCode}: {body}");
        }

        using (var fileAdminBefore = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + fileAdminAccessToken))
        {
            var body = await fileAdminBefore.Content.ReadAsStringAsync();
            Assert.True(
                fileAdminBefore.StatusCode == HttpStatusCode.OK,
                $"注销前 file-admin 令牌应有效，实际 {(int)fileAdminBefore.StatusCode}: {body}");
        }

        // Logout with iam-admin token + shared SSO session cookie.
        using (var logoutResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + iamAdminAccessToken,
                   cookieHeader: sessionCookieHeader))
        {
            await AssertLogoutSuccessAsync(
                logoutResponse,
                "iam-admin 登出",
                iamAdminAccessToken,
                fileAdminAccessToken,
                sessionToken,
                iamAdminJti,
                fileAdminJti,
                admin.PasswordHash);
        }

        // iam-admin token immediately rejected.
        using (var iamAdminAfter = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + iamAdminAccessToken))
        {
            await AssertInvalidTokenUnauthorizedAsync(
                iamAdminAfter,
                "iam-admin 登出后令牌",
                iamAdminAccessToken,
                iamAdminJti);
        }

        // Only the current token jti is revoked; the other client token is not revoked.
        var revokedRecords = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().ToListAsync());
        var revokedRecord = Assert.Single(
            revokedRecords,
            item => AuthFlowHelper.IsSha256HashOf(iamAdminJti, item.JtiHash));
        Assert.Equal(AuthFlowHelper.DefaultClientId, revokedRecord.ClientId);
        Assert.DoesNotContain(
            revokedRecords,
            item => AuthFlowHelper.IsSha256HashOf(fileAdminJti, item.JtiHash));

        // file-admin token remains valid: no broadcast SLO.
        using (var fileAdminAfter = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + fileAdminAccessToken))
        {
            var body = await fileAdminAfter.Content.ReadAsStringAsync();
            Assert.True(
                fileAdminAfter.StatusCode == HttpStatusCode.OK,
                $"登出不得广播撤销其他客户端令牌（无 SLO），file-admin 令牌应仍有效，实际 {(int)fileAdminAfter.StatusCode}: {body}");
            Assert.True(
                AuthFlowHelper.HasNoStoreCacheControl(fileAdminAfter),
                "userinfo 响应必须设置 Cache-Control: no-store");
            Assert.Equal("application/json", fileAdminAfter.Content.Headers.ContentType?.MediaType);

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            Assert.Equal(admin.Id.ToString(), root.GetProperty("sub").GetString());
            Assert.Equal(admin.Username, root.GetProperty("username").GetString());
            Assert.Equal(admin.DisplayName, root.GetProperty("displayName").GetString());
            Assert.True(root.GetProperty("enabled").GetBoolean());
        }

        // Shared SSO session is gone, so future authorization requires login again.
        var sessions = await host.QueryAsync(db => db.Sessions.AsNoTracking().ToListAsync());
        Assert.All(
            sessions.Where(item => AuthFlowHelper.IsSha256HashOf(sessionToken, item.TokenHash)),
            item => Assert.False(
                item.IsActive(DateTime.UtcNow),
                "登出后共享 SSO 会话必须被删除或撤销"));
    }

    [Fact]
    public async Task Logout_IsIdempotentWithoutCredentials_AndOpportunisticallyCleansExpiredRevocations()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);

        // 1. Logout with no credentials returns the unified 200 success envelope.
        using (var anonymousLogout = await AuthFlowHelper.PostLogoutAsync(client))
        {
            await AssertLogoutSuccessAsync(
                anonymousLogout,
                "无凭证登出",
                admin.PasswordHash);
        }

        // 2. Logout with malformed / invalid bearer tokens is still an idempotent 200.
        var invalidAuthorizationHeaders = new[]
        {
            "Bearer",
            "Bearer ",
            "Bearer not-a-jwt",
            "Bearer a.b.c",
            "Basic dXNlcjpwYXNz",
            "not-a-token"
        };
        foreach (var header in invalidAuthorizationHeaders)
        {
            using var response = await AuthFlowHelper.PostLogoutAsync(
                client,
                authorizationHeader: header);
            await AssertLogoutSuccessAsync(
                response,
                $"无效令牌登出: {header}",
                admin.PasswordHash);
        }

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var wrongKeyPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            tokenVersion: admin.TokenVersion);
        var wrongKeyToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            wrongKeyPayload,
            "wrong-logout-test-signing-key-0123456789abcdef");
        using (var wrongKeyResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + wrongKeyToken))
        {
            await AssertLogoutSuccessAsync(
                wrongKeyResponse,
                "错误签名令牌登出",
                wrongKeyToken,
                admin.PasswordHash);
        }

        var expiredPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            tokenVersion: admin.TokenVersion,
            issuedAtSeconds: nowUnix - 7200,
            lifetimeSeconds: 3600);
        var expiredToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            expiredPayload,
            AuthFlowHelper.TestSigningKey);
        using (var expiredResponse = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + expiredToken))
        {
            await AssertLogoutSuccessAsync(
                expiredResponse,
                "过期令牌登出",
                expiredToken,
                admin.PasswordHash);
        }

        // 3. Seed expired and unexpired revocation records; a valid logout triggers opportunistic cleanup.
        var expiredJtiA = "expired-logout-jti-a-" + Guid.NewGuid().ToString("N");
        var expiredJtiB = "expired-logout-jti-b-" + Guid.NewGuid().ToString("N");
        var activeJti = "active-logout-jti-" + Guid.NewGuid().ToString("N");
        var seedNow = DateTime.UtcNow;
        await host.ExecuteAsync(async db =>
        {
            db.RevokedTokens.Add(TestDataFactory.CreateRevokedToken(
                expiredJtiA,
                admin.Id,
                AuthFlowHelper.DefaultClientId,
                expiresAt: seedNow.AddHours(-2),
                revokedAt: seedNow.AddHours(-2)));
            db.RevokedTokens.Add(TestDataFactory.CreateRevokedToken(
                expiredJtiB,
                admin.Id,
                AuthFlowHelper.FileAdminClientId,
                expiresAt: seedNow.AddMinutes(-1),
                revokedAt: seedNow.AddMinutes(-30)));
            db.RevokedTokens.Add(TestDataFactory.CreateRevokedToken(
                activeJti,
                admin.Id,
                AuthFlowHelper.DefaultClientId,
                expiresAt: seedNow.AddMinutes(30),
                revokedAt: seedNow));
            await db.SaveChangesAsync();
        });

        var seededRecords = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().ToListAsync());
        Assert.Contains(seededRecords, item => AuthFlowHelper.IsSha256HashOf(expiredJtiA, item.JtiHash));
        Assert.Contains(seededRecords, item => AuthFlowHelper.IsSha256HashOf(expiredJtiB, item.JtiHash));
        Assert.Contains(seededRecords, item => AuthFlowHelper.IsSha256HashOf(activeJti, item.JtiHash));

        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var flow = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var accessToken = flow.Tokens.AccessToken;
        var idToken = flow.Tokens.IdToken;
        var jti = AuthFlowHelper.ParseJwt(accessToken).GetRequiredString("jti");
        var sessionCookieHeader = $"{AuthFlowHelper.DefaultCookieName}={sessionToken}";

        using (var firstLogout = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + accessToken,
                   cookieHeader: sessionCookieHeader))
        {
            await AssertLogoutSuccessAsync(
                firstLogout,
                "首次有效登出",
                accessToken,
                idToken,
                sessionToken,
                jti,
                admin.PasswordHash);
        }

        // Expired records are cleaned up; unexpired records and the current jti remain.
        var afterFirstLogout = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().ToListAsync());
        Assert.Single(afterFirstLogout, item => AuthFlowHelper.IsSha256HashOf(jti, item.JtiHash));
        Assert.Single(afterFirstLogout, item => AuthFlowHelper.IsSha256HashOf(activeJti, item.JtiHash));
        Assert.DoesNotContain(afterFirstLogout, item => AuthFlowHelper.IsSha256HashOf(expiredJtiA, item.JtiHash));
        Assert.DoesNotContain(afterFirstLogout, item => AuthFlowHelper.IsSha256HashOf(expiredJtiB, item.JtiHash));

        // 4. Repeated logout with the now-revoked token and stale cookie is still 200 and adds no duplicate row.
        using (var secondLogout = await AuthFlowHelper.PostLogoutAsync(
                   client,
                   authorizationHeader: "Bearer " + accessToken,
                   cookieHeader: sessionCookieHeader))
        {
            await AssertLogoutSuccessAsync(
                secondLogout,
                "重复登出",
                accessToken,
                idToken,
                sessionToken,
                jti,
                admin.PasswordHash);
        }

        var afterSecondLogout = await host.QueryAsync(db =>
            db.RevokedTokens.AsNoTracking().ToListAsync());
        Assert.Single(afterSecondLogout, item => AuthFlowHelper.IsSha256HashOf(jti, item.JtiHash));
        Assert.Single(afterSecondLogout, item => AuthFlowHelper.IsSha256HashOf(activeJti, item.JtiHash));
        Assert.DoesNotContain(afterSecondLogout, item => AuthFlowHelper.IsSha256HashOf(expiredJtiA, item.JtiHash));
        Assert.DoesNotContain(afterSecondLogout, item => AuthFlowHelper.IsSha256HashOf(expiredJtiB, item.JtiHash));

        using (var thirdLogout = await AuthFlowHelper.PostLogoutAsync(client))
        {
            await AssertLogoutSuccessAsync(
                thirdLogout,
                "重复无凭证登出",
                admin.PasswordHash);
        }
    }

    private static Task<IamUser> GetAdminAsync(IamTestHost host)
    {
        return host.QueryAsync(db =>
            db.Users.AsNoTracking().SingleAsync(
                user => user.Username == AuthFlowHelper.DefaultUsername));
    }

    private static async Task<HttpResponseMessage> SendAuthorizeAsync(
        HttpClient client,
        string cookieHeader)
    {
        var verifier = AuthFlowHelper.CreateCodeVerifier();
        var parameters = new List<KeyValuePair<string, string?>>
        {
            new KeyValuePair<string, string?>("response_type", "code"),
            new KeyValuePair<string, string?>("client_id", AuthFlowHelper.DefaultClientId),
            new KeyValuePair<string, string?>("redirect_uri", AuthFlowHelper.DefaultRedirectUri),
            new KeyValuePair<string, string?>("state", "state-" + Guid.NewGuid().ToString("N")),
            new KeyValuePair<string, string?>("code_challenge", AuthFlowHelper.ComputeCodeChallenge(verifier)),
            new KeyValuePair<string, string?>("code_challenge_method", "S256"),
            new KeyValuePair<string, string?>("scope", "openid profile")
        };

        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            AuthFlowHelper.BuildAuthorizeUrl(parameters));
        request.Headers.TryAddWithoutValidation("Cookie", cookieHeader);
        return await client.SendAsync(request);
    }

    private static async Task<string> AssertLogoutSuccessAsync(
        HttpResponseMessage response,
        string label,
        params string?[] secrets)
    {
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"{label}: 预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: logout 响应必须设置 Cache-Control: no-store");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(AuthFlowHelper.TestSigningKey, body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.True(
            root.TryGetProperty("code", out var codeProperty)
            && codeProperty.ValueKind == JsonValueKind.Number,
            $"{label}: 响应缺少 code 字段，响应体: {body}");
        Assert.Equal(IamErrorCodes.Success, codeProperty.GetInt32());
        Assert.True(
            root.TryGetProperty("message", out var messageProperty)
            && messageProperty.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(messageProperty.GetString()),
            $"{label}: 响应缺少非空 message 字段，响应体: {body}");
        Assert.True(
            !root.TryGetProperty("errors", out var errors)
            || errors.ValueKind == JsonValueKind.Null,
            $"{label}: 成功响应不得包含 errors 字段，响应体: {body}");

        foreach (var secret in secrets)
        {
            if (!string.IsNullOrEmpty(secret))
            {
                Assert.DoesNotContain(secret!, body, StringComparison.Ordinal);
            }
        }

        return body;
    }

    private static async Task AssertInvalidTokenUnauthorizedAsync(
        HttpResponseMessage response,
        string label,
        params string?[] secrets)
    {
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.Unauthorized,
            $"{label}: 预期 401，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 401 响应必须设置 Cache-Control: no-store");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.True(
            AuthFlowHelper.HasInvalidTokenWwwAuthenticate(response),
            $"{label}: 响应头必须包含 WWW-Authenticate: Bearer error=\"invalid_token\"");

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.True(
            root.TryGetProperty("error", out var errorProperty),
            $"{label}: 401 响应缺少 error 字段，响应体: {body}");
        Assert.Equal(OAuthErrorCodes.InvalidToken, errorProperty.GetString());
        Assert.True(
            root.TryGetProperty("error_description", out var descriptionProperty)
            && descriptionProperty.ValueKind == JsonValueKind.String
            && !string.IsNullOrWhiteSpace(descriptionProperty.GetString()),
            $"{label}: 401 响应缺少 error_description 字段，响应体: {body}");

        foreach (var forbidden in new[]
                 {
                     "sub", "username", "displayName", "enabled", "access_token", "id_token"
                 })
        {
            Assert.False(
                root.TryGetProperty(forbidden, out _),
                $"{label}: 401 响应不得包含字段 {forbidden}");
        }

        Assert.DoesNotContain(AuthFlowHelper.TestSigningKey, body, StringComparison.Ordinal);
        foreach (var secret in secrets)
        {
            if (!string.IsNullOrEmpty(secret))
            {
                Assert.DoesNotContain(secret!, body, StringComparison.Ordinal);
            }
        }
    }
}
