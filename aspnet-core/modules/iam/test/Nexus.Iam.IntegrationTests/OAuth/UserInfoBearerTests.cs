using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.Entities;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.OAuth;

public class UserInfoBearerTests
{
    [Fact]
    public async Task UserInfo_ValidAccessToken_ReturnsProfileJson()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var tokens = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);

        using var response = await AuthFlowHelper.GetUserInfoAsync(
            client,
            "Bearer " + tokens.Tokens.AccessToken);
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.OK,
            $"预期 200，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            "userinfo 响应必须设置 Cache-Control: no-store");
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(admin.PasswordHash, body, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.Tokens.AccessToken, body, StringComparison.Ordinal);
        Assert.DoesNotContain(tokens.Tokens.IdToken, body, StringComparison.Ordinal);
        Assert.DoesNotContain(AuthFlowHelper.TestSigningKey, body, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.Equal(admin.Id.ToString(), root.GetProperty("sub").GetString());
        Assert.Equal(admin.Username, root.GetProperty("username").GetString());
        Assert.Equal(admin.DisplayName, root.GetProperty("displayName").GetString());
        Assert.Equal(JsonValueKind.True, root.GetProperty("enabled").ValueKind);
        Assert.True(root.GetProperty("enabled").GetBoolean());

        var forbiddenKeys = new[]
        {
            "password",
            "passwordHash",
            "password_hash",
            "id_token",
            "access_token",
            "refresh_token",
            "tokenVersion",
            "roles",
            "role"
        };
        foreach (var forbidden in forbiddenKeys)
        {
            Assert.False(
                root.TryGetProperty(forbidden, out _),
                $"userinfo 响应不得包含字段 {forbidden}");
        }

        var wrapperKeys = new[] { "code", "message", "data", "success", "result" };
        foreach (var wrapper in wrapperKeys)
        {
            Assert.False(
                root.TryGetProperty(wrapper, out _),
                $"userinfo 响应必须是明文 JSON，不得包装字段 {wrapper}");
        }
    }

    [Fact]
    public async Task UserInfo_InvalidTokens_ReturnUnauthorizedInvalidTokenWithHeader()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var adminSession = await GetSessionAsync(host, sessionToken);
        var adminTokens = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var validAccessToken = adminTokens.Tokens.AccessToken;
        var validIdToken = adminTokens.Tokens.IdToken;
        var signingKey = AuthFlowHelper.TestSigningKey;
        var validPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            clientId: AuthFlowHelper.DefaultClientId,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion);

        // 1. Missing Authorization header.
        using (var response = await AuthFlowHelper.GetUserInfoAsync(client))
        {
            await AssertInvalidTokenAsync(response, "缺失 Bearer", null, admin.PasswordHash);
        }

        // 2. Malformed Authorization headers.
        var malformedHeaders = new[]
        {
            "Bearer",
            "Bearer ",
            "not-a-token",
            "Bearer not-a-jwt",
            "Basic dXNlcjpwYXNz",
            "Bearer a.b.c"
        };
        foreach (var header in malformedHeaders)
        {
            using var response = await AuthFlowHelper.GetUserInfoAsync(client, header);
            await AssertInvalidTokenAsync(
                response,
                $"格式错误 Bearer: {header}",
                header,
                admin.PasswordHash);
        }

        // 3. Tampered signature (flip signature bytes, keep base64url structure valid).
        var segments = validAccessToken.Split('.');
        var signatureBytes = AuthFlowHelper.Base64UrlDecode(segments[2]);
        signatureBytes[0] ^= 0xFF;
        var tamperedToken = segments[0] + "." + segments[1] + "."
            + AuthFlowHelper.Base64UrlEncode(signatureBytes);
        Assert.NotEqual(validAccessToken, tamperedToken);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + tamperedToken))
        {
            await AssertInvalidTokenAsync(response, "篡改签名", tamperedToken, admin.PasswordHash);
        }

        // 4. Signed with a different key.
        var wrongKeyToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            validPayload,
            "different-integration-test-signing-key-0123456789");
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + wrongKeyToken))
        {
            await AssertInvalidTokenAsync(response, "错误签名密钥", wrongKeyToken, admin.PasswordHash);
        }

        // 5. Expired token.
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expiredPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion,
            issuedAtSeconds: nowUnix - 7200,
            lifetimeSeconds: 3600);
        var expiredToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            expiredPayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + expiredToken))
        {
            await AssertInvalidTokenAsync(response, "过期令牌", expiredToken, admin.PasswordHash);
        }

        // 6. Wrong issuer.
        var wrongIssuerPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion,
            issuer: "https://evil.example");
        var wrongIssuerToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            wrongIssuerPayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + wrongIssuerToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "错误 issuer",
                wrongIssuerToken,
                admin.PasswordHash);
        }

        // 7. Unknown audience and audience that does not match client_id.
        var unknownAudiencePayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion);
        unknownAudiencePayload["aud"] = "unknown-client";
        var unknownAudienceToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            unknownAudiencePayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + unknownAudienceToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "未注册 audience",
                unknownAudienceToken,
                admin.PasswordHash);
        }

        var mismatchedAudiencePayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion);
        mismatchedAudiencePayload["aud"] = AuthFlowHelper.FileAdminClientId;
        var mismatchedAudienceToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            mismatchedAudiencePayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + mismatchedAudienceToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "audience 与 client_id 不一致",
                mismatchedAudienceToken,
                admin.PasswordHash);
        }

        // 8. alg=none and non-HS256 algorithm.
        var noneToken = AuthFlowHelper.CreateUnsignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader("none", "at+jwt"),
            validPayload);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + noneToken))
        {
            await AssertInvalidTokenAsync(response, "alg=none", noneToken, admin.PasswordHash);
        }

        var hs512Token = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader("HS512", "at+jwt"),
            validPayload,
            signingKey,
            useSha512: true);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + hs512Token))
        {
            await AssertInvalidTokenAsync(response, "非 HS256 算法", hs512Token, admin.PasswordHash);
        }

        // 9. Wrong header typ and wrong token_use.
        var wrongTypToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader("HS256", "JWT"),
            validPayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + wrongTypToken))
        {
            await AssertInvalidTokenAsync(response, "错误 header typ", wrongTypToken, admin.PasswordHash);
        }

        var wrongTokenUsePayload = ClonePayload(validPayload);
        wrongTokenUsePayload["token_use"] = "id";
        var wrongTokenUseToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            wrongTokenUsePayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + wrongTokenUseToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "错误 token_use",
                wrongTokenUseToken,
                admin.PasswordHash);
        }

        // 10. id_token used as Bearer access token.
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + validIdToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "id_token 冒充 access token",
                validIdToken,
                admin.PasswordHash);
        }

        // 11. Missing required claims.
        var requiredClaims = new[]
        {
            "iss",
            "sub",
            "aud",
            "client_id",
            "sid",
            "jti",
            "ver",
            "exp",
            "nbf",
            "token_use"
        };
        foreach (var claim in requiredClaims)
        {
            var payload = ClonePayload(validPayload);
            payload.Remove(claim);
            var token = AuthFlowHelper.CreateSignedJwt(
                AuthFlowHelper.CreateAccessTokenHeader(),
                payload,
                signingKey);
            using var response = await AuthFlowHelper.GetUserInfoAsync(
                client,
                "Bearer " + token);
            await AssertInvalidTokenAsync(
                response,
                $"缺失 claim {claim}",
                token,
                admin.PasswordHash);
        }

        // 12. Revoked jti.
        var revokedJti = "revoked-jti-" + Guid.NewGuid().ToString("N");
        var revokedPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            jti: revokedJti,
            tokenVersion: admin.TokenVersion);
        var revokedToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            revokedPayload,
            signingKey);
        await host.ExecuteAsync(async db =>
        {
            db.RevokedTokens.Add(
                TestDataFactory.CreateRevokedToken(
                    revokedJti,
                    admin.Id,
                    expiresAt: DateTime.UtcNow.AddHours(1)));
            await db.SaveChangesAsync();
        });
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + revokedToken))
        {
            await AssertInvalidTokenAsync(response, "已撤销 jti", revokedToken, admin.PasswordHash);
        }

        // 13. TokenVersion mismatch.
        var mismatchPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: adminSession.Id,
            tokenVersion: admin.TokenVersion + 1);
        var mismatchToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            mismatchPayload,
            signingKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + mismatchToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "TokenVersion 不匹配",
                mismatchToken,
                admin.PasswordHash);
        }

        // 14. Token belonging to a disabled user.
        const string disabledUsername = "userinfo-disabled-user";
        const string disabledPassword = "DisabledUser123";
        var disabledUser = await CreateUserAsync(
            host,
            disabledUsername,
            "用户信息禁用用户",
            disabledPassword);
        var disabledSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            disabledUsername,
            disabledPassword);
        var disabledTokens = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            disabledSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == disabledUser.Id);
            user.Enabled = false;
            await db.SaveChangesAsync();
        });
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + disabledTokens.Tokens.AccessToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "用户禁用后的令牌",
                disabledTokens.Tokens.AccessToken,
                disabledUser.PasswordHash);
        }

        // 15. Token belonging to a deleted user.
        const string deletedUsername = "userinfo-deleted-user";
        const string deletedPassword = "DeletedUser123";
        var deletedUser = await CreateUserAsync(
            host,
            deletedUsername,
            "用户信息删除用户",
            deletedPassword);
        var deletedSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            deletedUsername,
            deletedPassword);
        var deletedTokens = await AuthFlowHelper.AuthorizeAndExchangeAsync(
            client,
            deletedSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == deletedUser.Id);
            db.Users.Remove(user);
            await db.SaveChangesAsync();
        });
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + deletedTokens.Tokens.AccessToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "用户删除后的令牌",
                deletedTokens.Tokens.AccessToken,
                deletedUser.PasswordHash);
        }
    }

    [Fact]
    public async Task UserInfo_DoesNotRequireSsoSession_AndExpiredTokenCanReauthorizeWithValidSession()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var session = await GetSessionAsync(host, sessionToken);
        var tokens = await AuthFlowHelper.AuthorizeAndExchangeAsync(client, sessionToken);
        var oldAccessToken = tokens.Tokens.AccessToken;
        var oldIdToken = tokens.Tokens.IdToken;
        var oldJti = AuthFlowHelper.ParseJwt(oldAccessToken).GetRequiredString("jti");

        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + oldAccessToken))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(
                response.StatusCode == HttpStatusCode.OK,
                $"删除会话前 userinfo 应成功，实际 {(int)response.StatusCode}: {body}");
        }

        // Delete the SSO session row without adding any revocation record.
        await host.ExecuteAsync(async db =>
        {
            var entity = await db.Sessions.SingleAsync(item => item.Id == session.Id);
            db.Sessions.Remove(entity);
            await db.SaveChangesAsync();
        });

        var remainingSessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().CountAsync(item => item.Id == session.Id));
        Assert.Equal(0, remainingSessions);

        // Access token must still be accepted even though the SSO session is gone.
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + oldAccessToken))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(
                response.StatusCode == HttpStatusCode.OK,
                $"无 SSO 会话时 userinfo 应仍接受有效 access token，实际 {(int)response.StatusCode}: {body}");
            Assert.True(
                AuthFlowHelper.HasNoStoreCacheControl(response),
                "userinfo 响应必须设置 Cache-Control: no-store");
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            Assert.Equal(admin.Id.ToString(), root.GetProperty("sub").GetString());
            Assert.Equal(admin.Username, root.GetProperty("username").GetString());
            Assert.Equal(admin.DisplayName, root.GetProperty("displayName").GetString());
            Assert.True(root.GetProperty("enabled").GetBoolean());
        }

        // Expired access token is rejected.
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var expiredPayload = AuthFlowHelper.CreateAccessTokenPayload(
            admin.Id,
            sessionId: session.Id,
            tokenVersion: admin.TokenVersion,
            issuedAtSeconds: nowUnix - 7200,
            lifetimeSeconds: 3600);
        var expiredToken = AuthFlowHelper.CreateSignedJwt(
            AuthFlowHelper.CreateAccessTokenHeader(),
            expiredPayload,
            AuthFlowHelper.TestSigningKey);
        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + expiredToken))
        {
            await AssertInvalidTokenAsync(
                response,
                "过期令牌",
                expiredToken,
                admin.PasswordHash);
        }

        // A valid SSO session can reauthorize and obtain fresh tokens.
        var newSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        Assert.NotEqual(sessionToken, newSessionToken);
        var newCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, newSessionToken);
        var newTokens = await AuthFlowHelper.ExchangeAuthorizationCodeAsync(client, newCode);
        Assert.NotEqual(oldAccessToken, newTokens.AccessToken);
        Assert.NotEqual(oldIdToken, newTokens.IdToken);
        var newJti = AuthFlowHelper.ParseJwt(newTokens.AccessToken).GetRequiredString("jti");
        Assert.NotEqual(oldJti, newJti);

        var newSessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        Assert.Contains(
            newSessions,
            item => AuthFlowHelper.IsSha256HashOf(newSessionToken, item.TokenHash));

        using (var response = await AuthFlowHelper.GetUserInfoAsync(
                   client,
                   "Bearer " + newTokens.AccessToken))
        {
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(
                response.StatusCode == HttpStatusCode.OK,
                $"重新授权后的 access token 应可访问 userinfo，实际 {(int)response.StatusCode}: {body}");

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            Assert.Equal(admin.Id.ToString(), root.GetProperty("sub").GetString());
            Assert.Equal(admin.Username, root.GetProperty("username").GetString());
            Assert.Equal(admin.DisplayName, root.GetProperty("displayName").GetString());
            Assert.True(root.GetProperty("enabled").GetBoolean());
        }
    }

    private static Task<IamUser> GetAdminAsync(IamTestHost host)
    {
        return host.QueryAsync(db =>
            db.Users.AsNoTracking().SingleAsync(
                user => user.Username == AuthFlowHelper.DefaultUsername));
    }

    private static async Task<SsoSession> GetSessionAsync(IamTestHost host, string sessionToken)
    {
        var sessions = await host.QueryAsync(db =>
            db.Sessions.AsNoTracking().ToListAsync());
        return Assert.Single(
            sessions,
            session => AuthFlowHelper.IsSha256HashOf(sessionToken, session.TokenHash));
    }

    private static async Task<IamUser> CreateUserAsync(
        IamTestHost host,
        string username,
        string displayName,
        string password)
    {
        var user = TestDataFactory.CreateUser(
            username: username,
            displayName: displayName,
            passwordHash: new PasswordHasher().Hash(password));
        await host.ExecuteAsync(async db =>
        {
            db.Users.Add(user);
            await db.SaveChangesAsync();
        });
        return user;
    }

    private static Dictionary<string, object?> ClonePayload(
        IReadOnlyDictionary<string, object?> payload)
    {
        return payload.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
    }

    private static async Task AssertInvalidTokenAsync(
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
            root.TryGetProperty("error_description", out var descriptionProperty),
            $"{label}: 401 响应缺少 error_description 字段，响应体: {body}");
        Assert.Equal(JsonValueKind.String, descriptionProperty.ValueKind);
        Assert.False(
            string.IsNullOrWhiteSpace(descriptionProperty.GetString()),
            $"{label}: error_description 不能为空");

        foreach (var profileField in new[] { "sub", "username", "displayName", "enabled" })
        {
            Assert.False(
                root.TryGetProperty(profileField, out _),
                $"{label}: 401 响应不得包含用户字段 {profileField}");
        }

        Assert.False(root.TryGetProperty("access_token", out _));
        Assert.False(root.TryGetProperty("id_token", out _));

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
