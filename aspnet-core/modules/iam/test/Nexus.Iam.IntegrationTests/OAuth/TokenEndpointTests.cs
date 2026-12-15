using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Common;
using Nexus.Iam.Entities;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.OAuth;

public class TokenEndpointTests
{
    [Fact]
    public async Task Token_ValidCodeAndVerifier_IssuesSignedAccessAndIdTokensWithExpectedClaims()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var session = await GetSessionAsync(host, sessionToken);

        const string clientId = AuthFlowHelper.DefaultClientId;
        const string scope = "openid profile";
        var nonce = "nonce-" + Guid.NewGuid().ToString("N");
        var state = "state-" + Guid.NewGuid().ToString("N");
        var verifier = AuthFlowHelper.CreateCodeVerifier();
        var challenge = AuthFlowHelper.ComputeCodeChallenge(verifier);

        var authCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            sessionToken,
            clientId: clientId,
            redirectUri: AuthFlowHelper.DefaultRedirectUri,
            state: state,
            nonce: nonce,
            scope: scope,
            codeVerifier: verifier);

        Assert.Equal(state, authCode.State);
        Assert.Equal(nonce, authCode.Nonce);
        Assert.Equal(challenge, authCode.CodeChallenge);
        Assert.Equal(verifier, authCode.CodeVerifier);

        var beforeExchange = DateTime.UtcNow;
        using var tokenResponse = await AuthFlowHelper.PostTokenAsync(
            client,
            AuthFlowHelper.CreateTokenForm(authCode));
        var afterExchange = DateTime.UtcNow;
        var responseBody = await tokenResponse.Content.ReadAsStringAsync();

        Assert.True(
            tokenResponse.StatusCode == HttpStatusCode.OK,
            $"预期 200，实际 {(int)tokenResponse.StatusCode}，响应体: {responseBody}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(tokenResponse),
            "令牌端点响应必须设置 Cache-Control: no-store");
        Assert.True(
            AuthFlowHelper.HasPragmaNoCache(tokenResponse),
            "令牌端点响应必须设置 Pragma: no-cache");
        Assert.Equal("application/json", tokenResponse.Content.Headers.ContentType?.MediaType);
        Assert.DoesNotContain(AuthFlowHelper.TestSigningKey, responseBody, StringComparison.Ordinal);
        Assert.DoesNotContain(admin.PasswordHash, responseBody, StringComparison.Ordinal);

        using var document = JsonDocument.Parse(responseBody);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.False(
            root.TryGetProperty("refresh_token", out _),
            "令牌端点不得返回 refresh_token");
        Assert.Equal("Bearer", root.GetProperty("token_type").GetString());
        Assert.True(
            root.TryGetProperty("expires_in", out var expiresInProperty),
            "令牌响应必须包含 expires_in");
        Assert.True(
            expiresInProperty.TryGetInt32(out var expiresIn),
            "expires_in 必须为整数");
        Assert.Equal(3600, expiresIn);
        Assert.Equal(scope, root.GetProperty("scope").GetString());

        var accessToken = root.GetProperty("access_token").GetString();
        var idToken = root.GetProperty("id_token").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken), "令牌响应缺少 access_token");
        Assert.False(string.IsNullOrWhiteSpace(idToken), "令牌响应缺少 id_token");
        Assert.NotEqual(accessToken, idToken);

        var accessJwt = AuthFlowHelper.ParseJwt(accessToken);
        Assert.True(
            accessJwt.VerifyHs256(AuthFlowHelper.TestSigningKey),
            "access_token 必须使用配置的 HS256 签名密钥签发");
        Assert.Equal("HS256", accessJwt.GetHeaderString("alg"));
        Assert.Equal("at+jwt", accessJwt.GetHeaderString("typ"));
        Assert.Equal(AuthFlowHelper.DefaultIssuer, accessJwt.GetRequiredString("iss"));
        Assert.Equal(admin.Id.ToString(), accessJwt.GetRequiredString("sub"));
        Assert.Contains(clientId, accessJwt.GetAudiences());
        Assert.Equal(clientId, accessJwt.GetRequiredString("client_id"));
        Assert.Equal(session.Id.ToString(), accessJwt.GetRequiredString("sid"));
        var jti = accessJwt.GetRequiredString("jti");
        Assert.False(string.IsNullOrWhiteSpace(jti));
        Assert.Equal("access", accessJwt.GetRequiredString("token_use"));
        Assert.Equal(scope, accessJwt.GetRequiredString("scope"));
        Assert.Equal((long)admin.TokenVersion, accessJwt.GetRequiredLong("ver"));
        var accessIat = accessJwt.GetRequiredLong("iat");
        var accessNbf = accessJwt.GetRequiredLong("nbf");
        var accessExp = accessJwt.GetRequiredLong("exp");
        var beforeUnix = AuthFlowHelper.ToUnixSeconds(beforeExchange);
        var afterUnix = AuthFlowHelper.ToUnixSeconds(afterExchange);
        Assert.InRange(accessIat, beforeUnix - 5, afterUnix + 5);
        Assert.InRange(accessNbf, accessIat - 5, accessIat + 5);
        Assert.Equal((long)expiresIn, accessExp - accessIat);

        var forbiddenAccessClaims = new[]
        {
            "password",
            "passwordHash",
            "password_hash",
            "role",
            "roles",
            "isAdmin",
            "is_admin"
        };
        foreach (var forbidden in forbiddenAccessClaims)
        {
            Assert.False(
                accessJwt.HasClaim(forbidden),
                $"access_token 不得包含字段 {forbidden}");
        }

        var idJwt = AuthFlowHelper.ParseJwt(idToken);
        Assert.True(
            idJwt.VerifyHs256(AuthFlowHelper.TestSigningKey),
            "id_token 必须使用配置的 HS256 签名密钥签发");
        Assert.Equal("HS256", idJwt.GetHeaderString("alg"));
        Assert.Equal("JWT", idJwt.GetHeaderString("typ"));
        Assert.Equal(AuthFlowHelper.DefaultIssuer, idJwt.GetRequiredString("iss"));
        Assert.Equal(admin.Id.ToString(), idJwt.GetRequiredString("sub"));
        Assert.Contains(clientId, idJwt.GetAudiences());
        Assert.Equal(clientId, idJwt.GetRequiredString("azp"));
        Assert.Equal("id", idJwt.GetRequiredString("token_use"));
        Assert.Equal(nonce, idJwt.GetRequiredString("nonce"));
        Assert.Equal(
            AuthFlowHelper.ComputeAtHash(accessToken!),
            idJwt.GetRequiredString("at_hash"));
        Assert.Equal(session.Id.ToString(), idJwt.GetRequiredString("sid"));
        Assert.Equal(admin.Username, idJwt.GetRequiredString("preferred_username"));
        Assert.Equal(admin.DisplayName, idJwt.GetRequiredString("name"));
        var idIat = idJwt.GetRequiredLong("iat");
        var idExp = idJwt.GetRequiredLong("exp");
        Assert.Equal((long)expiresIn, idExp - idIat);
        var authTime = idJwt.GetRequiredLong("auth_time");
        Assert.InRange(
            authTime,
            AuthFlowHelper.ToUnixSeconds(session.CreatedAt) - 5,
            AuthFlowHelper.ToUnixSeconds(session.CreatedAt) + 5);

        var codeRecords = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().ToListAsync());
        var record = Assert.Single(
            codeRecords,
            item => AuthFlowHelper.IsSha256HashOf(authCode.Code, item.CodeHash));
        Assert.NotEqual(authCode.Code, record.CodeHash);
        Assert.NotNull(record.ConsumedAt);
        var consumedAt = record.ConsumedAt!.Value;
        Assert.InRange(
            AuthFlowHelper.ToUnixSeconds(consumedAt),
            beforeUnix - 5,
            afterUnix + 5);
        Assert.True(consumedAt >= record.CreatedAt);

        // A second authorization flow without nonce yields unique jti and omits nonce.
        var secondAuthCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            sessionToken,
            clientId: clientId,
            redirectUri: AuthFlowHelper.DefaultRedirectUri,
            state: "state-" + Guid.NewGuid().ToString("N"),
            nonce: null,
            scope: scope);
        var secondTokens = await AuthFlowHelper.ExchangeAuthorizationCodeAsync(client, secondAuthCode);
        using (var secondDocument = JsonDocument.Parse(secondTokens.ResponseBody))
        {
            Assert.False(
                secondDocument.RootElement.TryGetProperty("refresh_token", out _),
                "令牌端点不得返回 refresh_token");
        }

        var secondAccessJwt = AuthFlowHelper.ParseJwt(secondTokens.AccessToken);
        Assert.NotEqual(jti, secondAccessJwt.GetRequiredString("jti"));
        Assert.NotEqual(accessToken, secondTokens.AccessToken);
        var secondIdJwt = AuthFlowHelper.ParseJwt(secondTokens.IdToken);
        Assert.False(
            secondIdJwt.HasClaim("nonce"),
            "授权请求未提供 nonce 时 id_token 不得包含 nonce");
    }

    [Fact]
    public async Task Token_CodeReplayExpiredInvalidCrossClientRedirectMismatchOrPkceFailure_ReturnsInvalidGrant()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var admin = await GetAdminAsync(host);
        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var adminSession = await GetSessionAsync(host, sessionToken);

        // 1. Replay of a consumed authorization code.
        var replayCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);
        var replayTokens = await AuthFlowHelper.ExchangeAuthorizationCodeAsync(client, replayCode);
        Assert.False(string.IsNullOrWhiteSpace(replayTokens.AccessToken));
        using (var replayResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(replayCode)))
        {
            await AssertOAuthErrorAsync(
                replayResponse,
                "授权码重放",
                OAuthErrorCodes.InvalidGrant,
                replayCode.Code,
                replayCode.CodeVerifier,
                sessionToken);
        }

        // 2. Unknown authorization code.
        var unknownVerifier = AuthFlowHelper.CreateCodeVerifier();
        using (var unknownResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(
                       "unknown-code-" + Guid.NewGuid().ToString("N"),
                       AuthFlowHelper.DefaultRedirectUri,
                       AuthFlowHelper.DefaultClientId,
                       unknownVerifier)))
        {
            await AssertOAuthErrorAsync(
                unknownResponse,
                "未知授权码",
                OAuthErrorCodes.InvalidGrant,
                unknownVerifier);
        }

        // 3. Expired authorization code.
        var expiredVerifier = AuthFlowHelper.CreateCodeVerifier();
        var expiredCode = "expired-code-" + Guid.NewGuid().ToString("N");
        var expiredRecord = TestDataFactory.CreateAuthorizationCode(
            expiredCode,
            expiredVerifier,
            admin.Id,
            adminSession.Id,
            expiresAt: DateTime.UtcNow.AddMinutes(-1),
            createdAt: DateTime.UtcNow.AddMinutes(-5));
        await host.ExecuteAsync(async db =>
        {
            db.AuthorizationCodes.Add(expiredRecord);
            await db.SaveChangesAsync();
        });
        using (var expiredResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(
                       expiredCode,
                       AuthFlowHelper.DefaultRedirectUri,
                       AuthFlowHelper.DefaultClientId,
                       expiredVerifier)))
        {
            await AssertOAuthErrorAsync(
                expiredResponse,
                "过期授权码",
                OAuthErrorCodes.InvalidGrant,
                expiredCode,
                expiredVerifier);
        }

        await AssertCodeUnconsumedAsync(host, expiredCode, "过期授权码");

        // 4. redirect_uri mismatch and non-whitelisted redirect_uri.
        var redirectCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);
        var redirectForm = AuthFlowHelper.CreateTokenForm(redirectCode);
        AuthFlowHelper.SetField(redirectForm, "redirect_uri", AuthFlowHelper.FileAdminRedirectUri);
        using (var redirectResponse = await AuthFlowHelper.PostTokenAsync(client, redirectForm))
        {
            await AssertOAuthErrorAsync(
                redirectResponse,
                "redirect_uri 不一致",
                OAuthErrorCodes.InvalidGrant,
                redirectCode.Code,
                redirectCode.CodeVerifier);
        }

        await AssertCodeUnconsumedAsync(host, redirectCode.Code, "redirect_uri 不一致");

        var redirectFormOther = AuthFlowHelper.CreateTokenForm(redirectCode);
        AuthFlowHelper.SetField(redirectFormOther, "redirect_uri", "http://localhost:5666/callback");
        using (var redirectResponseOther = await AuthFlowHelper.PostTokenAsync(client, redirectFormOther))
        {
            await AssertOAuthErrorAsync(
                redirectResponseOther,
                "redirect_uri 非白名单",
                OAuthErrorCodes.InvalidGrant,
                redirectCode.Code,
                redirectCode.CodeVerifier);
        }

        await AssertCodeUnconsumedAsync(host, redirectCode.Code, "redirect_uri 非白名单");

        // 5. Cross-client authorization code.
        var crossClientCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);
        var crossClientForm = AuthFlowHelper.CreateTokenForm(crossClientCode);
        AuthFlowHelper.SetField(crossClientForm, "client_id", AuthFlowHelper.FileAdminClientId);
        AuthFlowHelper.SetField(
            crossClientForm,
            "redirect_uri",
            AuthFlowHelper.FileAdminRedirectUri);
        using (var crossClientResponse = await AuthFlowHelper.PostTokenAsync(client, crossClientForm))
        {
            await AssertOAuthErrorAsync(
                crossClientResponse,
                "跨客户端授权码",
                OAuthErrorCodes.InvalidGrant,
                crossClientCode.Code,
                crossClientCode.CodeVerifier);
        }

        await AssertCodeUnconsumedAsync(host, crossClientCode.Code, "跨客户端授权码");

        // 6. PKCE verifier mismatch.
        var pkceCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);
        var wrongVerifier = AuthFlowHelper.CreateCodeVerifier();
        var pkceForm = AuthFlowHelper.CreateTokenForm(pkceCode);
        AuthFlowHelper.SetField(pkceForm, "code_verifier", wrongVerifier);
        using (var pkceResponse = await AuthFlowHelper.PostTokenAsync(client, pkceForm))
        {
            await AssertOAuthErrorAsync(
                pkceResponse,
                "PKCE 校验失败",
                OAuthErrorCodes.InvalidGrant,
                pkceCode.Code,
                pkceCode.CodeVerifier,
                wrongVerifier);
        }

        await AssertCodeUnconsumedAsync(host, pkceCode.Code, "PKCE 校验失败");

        // 7. Unsupported challenge method stored on the authorization code.
        var plainVerifier = AuthFlowHelper.CreateCodeVerifier();
        var plainCode = "plain-method-code-" + Guid.NewGuid().ToString("N");
        var plainRecord = TestDataFactory.CreateAuthorizationCode(
            plainCode,
            plainVerifier,
            admin.Id,
            adminSession.Id,
            codeChallengeMethod: "plain");
        await host.ExecuteAsync(async db =>
        {
            db.AuthorizationCodes.Add(plainRecord);
            await db.SaveChangesAsync();
        });
        using (var plainResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(
                       plainCode,
                       AuthFlowHelper.DefaultRedirectUri,
                       AuthFlowHelper.DefaultClientId,
                       plainVerifier)))
        {
            await AssertOAuthErrorAsync(
                plainResponse,
                "非 S256 challenge method",
                OAuthErrorCodes.InvalidGrant,
                plainCode,
                plainVerifier);
        }

        await AssertCodeUnconsumedAsync(host, plainCode, "非 S256 challenge method");

        // 8. Revoked and expired SSO sessions bound to fresh authorization codes.
        var revokedSessionRaw = "revoked-session-" + Guid.NewGuid().ToString("N");
        var revokedSession = TestDataFactory.CreateSession(
            admin.Id,
            revokedSessionRaw,
            expiresAt: DateTime.UtcNow.AddMinutes(30),
            revokedAt: DateTime.UtcNow.AddMinutes(-1));
        var revokedSessionVerifier = AuthFlowHelper.CreateCodeVerifier();
        var revokedSessionCode = "revoked-session-code-" + Guid.NewGuid().ToString("N");
        await InsertSessionAndCodeAsync(
            host,
            revokedSession,
            TestDataFactory.CreateAuthorizationCode(
                revokedSessionCode,
                revokedSessionVerifier,
                admin.Id,
                revokedSession.Id));
        using (var revokedSessionResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(
                       revokedSessionCode,
                       AuthFlowHelper.DefaultRedirectUri,
                       AuthFlowHelper.DefaultClientId,
                       revokedSessionVerifier)))
        {
            await AssertOAuthErrorAsync(
                revokedSessionResponse,
                "已撤销会话授权码",
                OAuthErrorCodes.InvalidGrant,
                revokedSessionCode,
                revokedSessionVerifier);
        }

        await AssertCodeUnconsumedAsync(host, revokedSessionCode, "已撤销会话授权码");

        var expiredSessionRaw = "expired-session-" + Guid.NewGuid().ToString("N");
        var expiredSession = TestDataFactory.CreateSession(
            admin.Id,
            expiredSessionRaw,
            expiresAt: DateTime.UtcNow.AddMinutes(-1),
            revokedAt: null,
            createdAt: DateTime.UtcNow.AddMinutes(-30));
        var expiredSessionVerifier = AuthFlowHelper.CreateCodeVerifier();
        var expiredSessionCode = "expired-session-code-" + Guid.NewGuid().ToString("N");
        await InsertSessionAndCodeAsync(
            host,
            expiredSession,
            TestDataFactory.CreateAuthorizationCode(
                expiredSessionCode,
                expiredSessionVerifier,
                admin.Id,
                expiredSession.Id));
        using (var expiredSessionResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(
                       expiredSessionCode,
                       AuthFlowHelper.DefaultRedirectUri,
                       AuthFlowHelper.DefaultClientId,
                       expiredSessionVerifier)))
        {
            await AssertOAuthErrorAsync(
                expiredSessionResponse,
                "已过期会话授权码",
                OAuthErrorCodes.InvalidGrant,
                expiredSessionCode,
                expiredSessionVerifier);
        }

        await AssertCodeUnconsumedAsync(host, expiredSessionCode, "已过期会话授权码");

        // 9. Authorization code belonging to a disabled user.
        const string disabledUsername = "token-disabled-user";
        const string disabledPassword = "DisabledUser123";
        var disabledUser = await CreateUserAsync(
            host,
            disabledUsername,
            "令牌禁用用户",
            disabledPassword);
        var disabledSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            disabledUsername,
            disabledPassword);
        var disabledUserCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            disabledSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == disabledUser.Id);
            user.Enabled = false;
            await db.SaveChangesAsync();
        });
        using (var disabledUserResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(disabledUserCode)))
        {
            await AssertOAuthErrorAsync(
                disabledUserResponse,
                "已禁用用户授权码",
                OAuthErrorCodes.InvalidGrant,
                disabledUserCode.Code,
                disabledUserCode.CodeVerifier,
                disabledSessionToken);
        }

        await AssertCodeUnconsumedAsync(host, disabledUserCode.Code, "已禁用用户授权码");

        // 10. Authorization code belonging to a deleted user.
        const string deletedUsername = "token-deleted-user";
        const string deletedPassword = "DeletedUser123";
        var deletedUser = await CreateUserAsync(
            host,
            deletedUsername,
            "令牌删除用户",
            deletedPassword);
        var deletedSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            deletedUsername,
            deletedPassword);
        var deletedUserCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            deletedSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == deletedUser.Id);
            db.Users.Remove(user);
            await db.SaveChangesAsync();
        });
        using (var deletedUserResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(deletedUserCode)))
        {
            await AssertOAuthErrorAsync(
                deletedUserResponse,
                "已删除用户授权码",
                OAuthErrorCodes.InvalidGrant,
                deletedUserCode.Code,
                deletedUserCode.CodeVerifier,
                deletedSessionToken);
        }
    }

    [Fact]
    public async Task Token_UnsupportedGrantTypesIncludingRefresh_ReturnUnsupportedGrantType_AndSessionOrUserInvalidRejectsCode()
    {
        await using var host = IamTestHost.Start(
            settings: AuthFlowHelper.CreateSettings(),
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        using var client = AuthFlowHelper.CreateNoCookieClient(host);
        var sessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var validCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(client, sessionToken);

        var unsupportedGrantTypes = new[]
        {
            "refresh_token",
            "client_credentials",
            "password",
            "urn:ietf:params:oauth:grant-type:device_code"
        };
        foreach (var grantType in unsupportedGrantTypes)
        {
            var form = AuthFlowHelper.CreateTokenForm(validCode);
            AuthFlowHelper.SetField(form, "grant_type", grantType);
            if (string.Equals(grantType, "refresh_token", StringComparison.Ordinal))
            {
                form.Add(new KeyValuePair<string, string?>(
                    "refresh_token",
                    "dummy-refresh-token-" + Guid.NewGuid().ToString("N")));
            }

            using var response = await AuthFlowHelper.PostTokenAsync(client, form);
            await AssertOAuthErrorAsync(
                response,
                $"grant_type={grantType}",
                OAuthErrorCodes.UnsupportedGrantType,
                validCode.Code,
                validCode.CodeVerifier);
        }

        await AssertCodeUnconsumedAsync(host, validCode.Code, "不支持的 grant_type");

        var validTokens = await AuthFlowHelper.ExchangeAuthorizationCodeAsync(client, validCode);
        Assert.False(string.IsNullOrWhiteSpace(validTokens.AccessToken));
        using (var validResponseDocument = JsonDocument.Parse(validTokens.ResponseBody))
        {
            Assert.False(
                validResponseDocument.RootElement.TryGetProperty("refresh_token", out _),
                "授权码兑换成功响应不得返回 refresh_token");
        }

        // 1. Authorization code bound to a deleted SSO session.
        var deletedSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(client);
        var deletedSessionCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            deletedSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var sessions = await db.Sessions.ToListAsync();
            var session = sessions.Single(
                item => AuthFlowHelper.IsSha256HashOf(deletedSessionToken, item.TokenHash));
            db.Sessions.Remove(session);
            await db.SaveChangesAsync();
        });
        using (var deletedSessionResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(deletedSessionCode)))
        {
            await AssertOAuthErrorAsync(
                deletedSessionResponse,
                "会话已删除",
                OAuthErrorCodes.InvalidGrant,
                deletedSessionCode.Code,
                deletedSessionCode.CodeVerifier,
                deletedSessionToken);
        }

        // 2. Authorization code belonging to a disabled user.
        const string disabledUsername = "grant-disabled-user";
        const string disabledPassword = "DisabledUser123";
        var disabledUser = await CreateUserAsync(
            host,
            disabledUsername,
            "授权禁用用户",
            disabledPassword);
        var disabledSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            disabledUsername,
            disabledPassword);
        var disabledCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            disabledSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == disabledUser.Id);
            user.Enabled = false;
            await db.SaveChangesAsync();
        });
        using (var disabledResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(disabledCode)))
        {
            await AssertOAuthErrorAsync(
                disabledResponse,
                "用户已禁用",
                OAuthErrorCodes.InvalidGrant,
                disabledCode.Code,
                disabledCode.CodeVerifier,
                disabledSessionToken);
        }

        await AssertCodeUnconsumedAsync(host, disabledCode.Code, "用户已禁用");

        // 3. Authorization code belonging to a deleted user.
        const string deletedUsername = "grant-deleted-user";
        const string deletedPassword = "DeletedUser123";
        var deletedUser = await CreateUserAsync(
            host,
            deletedUsername,
            "授权删除用户",
            deletedPassword);
        var deletedUserSessionToken = await AuthFlowHelper.LoginAndGetSessionTokenAsync(
            client,
            deletedUsername,
            deletedPassword);
        var deletedUserCode = await AuthFlowHelper.IssueAuthorizationCodeAsync(
            client,
            deletedUserSessionToken);
        await host.ExecuteAsync(async db =>
        {
            var user = await db.Users.SingleAsync(item => item.Id == deletedUser.Id);
            db.Users.Remove(user);
            await db.SaveChangesAsync();
        });
        using (var deletedUserResponse = await AuthFlowHelper.PostTokenAsync(
                   client,
                   AuthFlowHelper.CreateTokenForm(deletedUserCode)))
        {
            await AssertOAuthErrorAsync(
                deletedUserResponse,
                "用户已删除",
                OAuthErrorCodes.InvalidGrant,
                deletedUserCode.Code,
                deletedUserCode.CodeVerifier,
                deletedUserSessionToken);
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

    private static async Task InsertSessionAndCodeAsync(
        IamTestHost host,
        SsoSession session,
        AuthorizationCode code)
    {
        await host.ExecuteAsync(async db =>
        {
            db.Sessions.Add(session);
            await db.SaveChangesAsync();
            db.AuthorizationCodes.Add(code);
            await db.SaveChangesAsync();
        });
    }

    private static async Task AssertCodeUnconsumedAsync(
        IamTestHost host,
        string rawCode,
        string label)
    {
        var records = await host.QueryAsync(db =>
            db.AuthorizationCodes.AsNoTracking().ToListAsync());
        var record = records.SingleOrDefault(
            item => AuthFlowHelper.IsSha256HashOf(rawCode, item.CodeHash));
        Assert.True(record is not null, $"{label}: 授权码记录应仍存在");
        Assert.Null(record!.ConsumedAt);
    }

    private static async Task AssertOAuthErrorAsync(
        HttpResponseMessage response,
        string label,
        string expectedError,
        params string?[] secrets)
    {
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(
            response.StatusCode == HttpStatusCode.BadRequest,
            $"{label}: 预期 400，实际 {(int)response.StatusCode}，响应体: {body}");
        Assert.True(
            AuthFlowHelper.HasNoStoreCacheControl(response),
            $"{label}: 令牌端点错误响应必须设置 Cache-Control: no-store");
        Assert.Null(response.Headers.Location);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);

        using var document = JsonDocument.Parse(body);
        var root = document.RootElement;
        Assert.Equal(JsonValueKind.Object, root.ValueKind);
        Assert.True(
            root.TryGetProperty("error", out var errorProperty),
            $"{label}: OAuth 错误响应缺少 error 字段，响应体: {body}");
        Assert.Equal(expectedError, errorProperty.GetString());
        Assert.True(
            root.TryGetProperty("error_description", out var descriptionProperty),
            $"{label}: OAuth 错误响应缺少 error_description 字段，响应体: {body}");
        Assert.Equal(JsonValueKind.String, descriptionProperty.ValueKind);
        Assert.False(
            string.IsNullOrWhiteSpace(descriptionProperty.GetString()),
            $"{label}: error_description 不能为空");
        Assert.False(
            root.TryGetProperty("access_token", out _),
            $"{label}: 失败响应不得包含 access_token");
        Assert.False(
            root.TryGetProperty("id_token", out _),
            $"{label}: 失败响应不得包含 id_token");
        Assert.False(
            root.TryGetProperty("refresh_token", out _),
            $"{label}: 令牌端点不得返回 refresh_token");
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
