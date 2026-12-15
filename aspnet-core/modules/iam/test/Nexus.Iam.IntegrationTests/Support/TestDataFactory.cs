using Nexus.Iam.Entities;

namespace Nexus.Iam.IntegrationTests.Support;

internal static class TestDataFactory
{
    public static IamUser CreateUser(
        Guid? id = null,
        string username = "integration-user",
        string displayName = "集成测试用户",
        string passwordHash = "pbkdf2-sha256$100000$c2FsdA==$aGFzaA==",
        bool enabled = true,
        int tokenVersion = 0)
    {
        return new IamUser(
            id ?? Guid.NewGuid(),
            username,
            displayName,
            passwordHash,
            enabled,
            tokenVersion);
    }

    public static IamApp CreateApp(
        Guid? id = null,
        string name = "集成测试应用",
        string code = "integration-app",
        string url = "http://localhost:5999/",
        string? description = null)
    {
        return new IamApp(
            id ?? Guid.NewGuid(),
            name,
            code,
            url,
            description);
    }

    public static SsoSession CreateSession(
        Guid userId,
        string rawSessionToken,
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        DateTime? createdAt = null,
        Guid? id = null)
    {
        var now = DateTime.UtcNow;
        return new SsoSession(
            id ?? Guid.NewGuid(),
            userId,
            AuthFlowHelper.Sha256Hex(rawSessionToken),
            expiresAt ?? now.AddMinutes(30),
            revokedAt,
            createdAt ?? now);
    }

    public static AuthorizationCode CreateAuthorizationCode(
        string code,
        string codeVerifier,
        Guid userId,
        Guid sessionId,
        string clientId = "iam-admin",
        string redirectUri = AuthFlowHelper.DefaultRedirectUri,
        string codeChallengeMethod = "S256",
        string scope = "openid profile",
        string? nonce = null,
        DateTime? expiresAt = null,
        DateTime? consumedAt = null,
        DateTime? createdAt = null,
        Guid? id = null)
    {
        var now = DateTime.UtcNow;
        var codeChallenge = string.Equals(codeChallengeMethod, "S256", StringComparison.Ordinal)
            ? AuthFlowHelper.ComputeCodeChallenge(codeVerifier)
            : codeVerifier;
        return new AuthorizationCode(
            id ?? Guid.NewGuid(),
            AuthFlowHelper.Sha256Hex(code),
            clientId,
            userId,
            sessionId,
            redirectUri,
            codeChallenge,
            codeChallengeMethod,
            scope,
            nonce,
            expiresAt ?? now.AddSeconds(60),
            consumedAt,
            createdAt ?? now);
    }

    public static RevokedToken CreateRevokedToken(
        string jti,
        Guid userId,
        string clientId = "iam-admin",
        DateTime? expiresAt = null,
        DateTime? revokedAt = null,
        Guid? id = null)
    {
        var now = DateTime.UtcNow;
        return new RevokedToken(
            id ?? Guid.NewGuid(),
            AuthFlowHelper.Sha256Hex(jti),
            userId,
            clientId,
            expiresAt ?? now.AddMinutes(60),
            revokedAt ?? now,
            now);
    }
}
