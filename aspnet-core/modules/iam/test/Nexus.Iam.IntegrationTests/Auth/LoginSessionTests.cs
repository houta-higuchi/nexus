using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auth;

public class LoginSessionTests
{
    [Fact]
    public async Task Login_ValidCredentials_CreatesHashedSessionSetsCookieReturnsRedirect()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await host.QueryAsync(db =>
            db.Users.AsNoTracking().SingleAsync(
                user => user.Username == AuthFlowHelper.DefaultUsername));

        var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
        using var client = AuthFlowHelper.CreateNoCookieClient(host);

        var response = await AuthFlowHelper.PostLoginAsync(
            client,
            AuthFlowHelper.DefaultUsername,
            AuthFlowHelper.DefaultPassword,
            returnTo);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            "登录成功响应必须设置 Cache-Control: no-store");

        var body = await response.Content.ReadAsStringAsync();
        using (var document = JsonDocument.Parse(body))
        {
            var root = document.RootElement;
            Assert.Equal(IamErrorCodes.Success, root.GetProperty("code").GetInt32());
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("message").GetString()));
            var data = root.GetProperty("data");
            Assert.Equal(returnTo, data.GetProperty("redirectUrl").GetString());
        }

        var cookies = AuthFlowHelper.ParseSetCookies(response);
        var sessionCookie = AuthFlowHelper.FindCookie(
            cookies,
            AuthFlowHelper.DefaultCookieName);
        Assert.NotNull(sessionCookie);
        Assert.False(string.IsNullOrEmpty(sessionCookie!.Value));
        Assert.True(sessionCookie.HttpOnly);
        Assert.Equal("/", sessionCookie.Path);
        Assert.Equal("lax", sessionCookie.SameSite?.ToLowerInvariant());
        Assert.False(sessionCookie.Secure);
        Assert.DoesNotContain(
            AuthFlowHelper.DefaultPassword,
            sessionCookie.Value,
            StringComparison.Ordinal);
        Assert.NotEqual(AuthFlowHelper.DefaultPassword, sessionCookie.Value);

        var cookieLifetimeMinutes = AuthFlowHelper.GetCookieLifetimeMinutes(
            sessionCookie,
            DateTimeOffset.UtcNow);
        Assert.NotNull(cookieLifetimeMinutes);
        Assert.InRange(cookieLifetimeMinutes!.Value, 478.0, 482.0);

        var sessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        var session = Assert.Single(sessions);
        Assert.Equal(admin.Id, session.UserId);
        Assert.Null(session.RevokedAt);
        Assert.NotEqual(sessionCookie.Value, session.TokenHash);
        Assert.True(
            AuthFlowHelper.IsSha256HashOf(sessionCookie.Value, session.TokenHash),
            "会话记录必须保存 Cookie 令牌的 SHA-256 哈希");
        Assert.InRange(
            (session.ExpiresAt - session.CreatedAt).TotalMinutes,
            478.0,
            482.0);
    }

    [Fact]
    public async Task Login_InvalidDisabledOrMissingUser_ReturnsGenericUnauthorizedWithoutSession()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var hasher = new PasswordHasher();
        const string disabledUsername = "disabled-login-user";
        const string disabledPassword = "DisabledUser123";
        const string deletedUsername = "deleted-login-user";
        const string deletedPassword = "DeletedUser123";

        var disabledUser = TestDataFactory.CreateUser(
            username: disabledUsername,
            passwordHash: hasher.Hash(disabledPassword),
            enabled: false);
        var deletedUser = TestDataFactory.CreateUser(
            username: deletedUsername,
            passwordHash: hasher.Hash(deletedPassword),
            enabled: true);

        await host.ExecuteAsync(async db =>
        {
            db.Users.Add(disabledUser);
            db.Users.Add(deletedUser);
            await db.SaveChangesAsync();
        });

        var deletedUserId = deletedUser.Id;
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == deletedUserId);
            db.Users.Remove(user);
            await db.SaveChangesAsync();
        });

        var deletedUserCount = await host.QueryAsync(db =>
            db.Users.AsNoTracking().CountAsync(user => user.Username == deletedUsername));
        Assert.Equal(0, deletedUserCount);

        var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
        using var client = AuthFlowHelper.CreateNoCookieClient(host);

        var attempts = new (string Label, string Username, string Password)[]
        {
            ("错误密码", AuthFlowHelper.DefaultUsername, "WrongPassword123"),
            ("用户不存在", "missing-login-user", "MissingUser123"),
            ("用户禁用", disabledUsername, disabledPassword),
            ("用户已删除", deletedUsername, deletedPassword)
        };

        var failureSignatures = new List<(HttpStatusCode StatusCode, int Code, string Message)>();

        foreach (var attempt in attempts)
        {
            var response = await AuthFlowHelper.PostLoginAsync(
                client,
                attempt.Username,
                attempt.Password,
                returnTo);
            var body = await response.Content.ReadAsStringAsync();

            Assert.True(
                response.StatusCode == HttpStatusCode.Unauthorized,
                $"{attempt.Label}: 预期 401，实际 {(int)response.StatusCode}，响应体: {body}");
            Assert.True(
                AuthFlowHelper.HasNoStoreCacheControl(response),
                $"{attempt.Label}: 登录失败响应必须设置 Cache-Control: no-store");

            var cookies = AuthFlowHelper.ParseSetCookies(response);
            Assert.Null(AuthFlowHelper.FindCookie(cookies, AuthFlowHelper.DefaultCookieName));

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            var code = root.GetProperty("code").GetInt32();
            var message = root.GetProperty("message").GetString();

            Assert.Equal(IamErrorCodes.Unauthorized, code);
            Assert.Equal(LoginFailureMessages.GenericMessage, message);
            Assert.True(
                !root.TryGetProperty("errors", out var errors)
                    || errors.ValueKind == JsonValueKind.Null,
                $"{attempt.Label}: 登录失败响应不得返回字段级错误");
            Assert.DoesNotContain(attempt.Password, body, StringComparison.Ordinal);
            Assert.DoesNotContain("不存在", body, StringComparison.Ordinal);
            Assert.DoesNotContain("禁用", body, StringComparison.Ordinal);
            Assert.DoesNotContain("已删除", body, StringComparison.Ordinal);
            Assert.DoesNotContain("disabled", body, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("deleted", body, StringComparison.OrdinalIgnoreCase);

            failureSignatures.Add((response.StatusCode, code, message ?? string.Empty));
        }

        Assert.Single(failureSignatures.Distinct());

        var sessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        Assert.Empty(sessions);
    }

    [Fact]
    public async Task Login_ConfigurableCookieAndSessionLifetime_ReplacesExistingSession()
    {
        const string customCookieName = "custom_iam_session";
        const int customLifetimeMinutes = 30;

        var settings = new Dictionary<string, string?>
        {
            ["Iam:Auth:CookieName"] = customCookieName,
            ["Iam:Auth:SessionLifetimeMinutes"] = customLifetimeMinutes.ToString(
                CultureInfo.InvariantCulture),
            ["Iam:Auth:CookieSecure"] = "true"
        };

        await using (var customHost = IamTestHost.Start(
            settings: settings,
            environmentName: "Development"))
        {
            await IamTestHost.WaitForDatabaseAsync(customHost);

            var admin = await customHost.QueryAsync(db =>
                db.Users.AsNoTracking().SingleAsync(
                    user => user.Username == AuthFlowHelper.DefaultUsername));
            var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
            using var client = AuthFlowHelper.CreateNoCookieClient(customHost);

            var firstResponse = await AuthFlowHelper.PostLoginAsync(
                client,
                AuthFlowHelper.DefaultUsername,
                AuthFlowHelper.DefaultPassword,
                returnTo);
            Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);

            var firstCookies = AuthFlowHelper.ParseSetCookies(firstResponse);
            var firstCookie = AuthFlowHelper.FindCookie(firstCookies, customCookieName);
            Assert.NotNull(firstCookie);
            Assert.Null(AuthFlowHelper.FindCookie(firstCookies, AuthFlowHelper.DefaultCookieName));
            Assert.False(string.IsNullOrEmpty(firstCookie!.Value));
            Assert.True(firstCookie.HttpOnly);
            Assert.True(firstCookie.Secure);
            Assert.Equal("/", firstCookie.Path);
            Assert.Equal("lax", firstCookie.SameSite?.ToLowerInvariant());

            var firstLifetimeMinutes = AuthFlowHelper.GetCookieLifetimeMinutes(
                firstCookie,
                DateTimeOffset.UtcNow);
            Assert.NotNull(firstLifetimeMinutes);
            Assert.InRange(
                firstLifetimeMinutes!.Value,
                customLifetimeMinutes - 2.0,
                customLifetimeMinutes + 2.0);

            var firstSessions = await customHost.QueryAsync(db =>
                db.Sessions.AsNoTracking().ToListAsync());
            var firstSession = Assert.Single(firstSessions);
            Assert.Equal(admin.Id, firstSession.UserId);
            Assert.Null(firstSession.RevokedAt);
            Assert.True(
                AuthFlowHelper.IsSha256HashOf(firstCookie.Value, firstSession.TokenHash));
            Assert.InRange(
                (firstSession.ExpiresAt - firstSession.CreatedAt).TotalMinutes,
                customLifetimeMinutes - 2.0,
                customLifetimeMinutes + 2.0);

            var secondResponse = await AuthFlowHelper.PostLoginAsync(
                client,
                AuthFlowHelper.DefaultUsername,
                AuthFlowHelper.DefaultPassword,
                returnTo,
                cookieHeader: $"{customCookieName}={firstCookie.Value}");
            Assert.Equal(HttpStatusCode.OK, secondResponse.StatusCode);

            var secondCookies = AuthFlowHelper.ParseSetCookies(secondResponse);
            var secondCookie = AuthFlowHelper.FindCookie(secondCookies, customCookieName);
            Assert.NotNull(secondCookie);
            Assert.True(secondCookie!.HttpOnly);
            Assert.True(secondCookie.Secure);
            Assert.False(string.IsNullOrEmpty(secondCookie.Value));
            Assert.NotEqual(firstCookie.Value, secondCookie.Value);

            var secondLifetimeMinutes = AuthFlowHelper.GetCookieLifetimeMinutes(
                secondCookie,
                DateTimeOffset.UtcNow);
            Assert.NotNull(secondLifetimeMinutes);
            Assert.InRange(
                secondLifetimeMinutes!.Value,
                customLifetimeMinutes - 2.0,
                customLifetimeMinutes + 2.0);

            var now = DateTime.UtcNow;
            var secondSessions = await customHost.QueryAsync(db =>
                db.Sessions.AsNoTracking().ToListAsync());
            var oldSessions = secondSessions
                .Where(item => AuthFlowHelper.IsSha256HashOf(firstCookie.Value, item.TokenHash))
                .ToList();
            Assert.All(
                oldSessions,
                item => Assert.False(item.IsActive(now), "再次登录后旧会话必须被删除或失效"));

            var activeSessions = secondSessions.Where(item => item.IsActive(now)).ToList();
            var activeSession = Assert.Single(activeSessions);
            Assert.Equal(admin.Id, activeSession.UserId);
            Assert.True(
                AuthFlowHelper.IsSha256HashOf(secondCookie.Value, activeSession.TokenHash));
            Assert.InRange(
                (activeSession.ExpiresAt - activeSession.CreatedAt).TotalMinutes,
                customLifetimeMinutes - 2.0,
                customLifetimeMinutes + 2.0);
        }

        await using (var defaultHost = IamTestHost.Start(environmentName: "Development"))
        {
            await IamTestHost.WaitForDatabaseAsync(defaultHost);

            var returnTo = AuthFlowHelper.CreateAuthorizeReturnTo();
            using var client = AuthFlowHelper.CreateNoCookieClient(defaultHost);

            var response = await AuthFlowHelper.PostLoginAsync(
                client,
                AuthFlowHelper.DefaultUsername,
                AuthFlowHelper.DefaultPassword,
                returnTo);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            var cookies = AuthFlowHelper.ParseSetCookies(response);
            var sessionCookie = AuthFlowHelper.FindCookie(
                cookies,
                AuthFlowHelper.DefaultCookieName);
            Assert.NotNull(sessionCookie);
            Assert.Null(AuthFlowHelper.FindCookie(cookies, customCookieName));
            Assert.True(sessionCookie!.HttpOnly);
            Assert.False(sessionCookie.Secure);
            Assert.Equal("/", sessionCookie.Path);
            Assert.Equal("lax", sessionCookie.SameSite?.ToLowerInvariant());

            var lifetimeMinutes = AuthFlowHelper.GetCookieLifetimeMinutes(
                sessionCookie,
                DateTimeOffset.UtcNow);
            Assert.NotNull(lifetimeMinutes);
            Assert.InRange(lifetimeMinutes!.Value, 478.0, 482.0);

            var sessions = await defaultHost.QueryAsync(db =>
                db.Sessions.AsNoTracking().ToListAsync());
            var session = Assert.Single(sessions);
            Assert.True(
                AuthFlowHelper.IsSha256HashOf(sessionCookie.Value, session.TokenHash));
            Assert.InRange(
                (session.ExpiresAt - session.CreatedAt).TotalMinutes,
                478.0,
                482.0);
        }
    }
}
