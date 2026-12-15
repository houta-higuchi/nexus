namespace Nexus.Iam.Revocation;

/// <summary>
/// Idempotent logout handling for <c>POST /api/auth/logout</c>: optionally revokes
/// the presented access token's jti and the presented SSO session, never failing
/// when credentials are missing, malformed or already invalid.
/// </summary>
public interface IAuthLogoutService
{
    Task LogoutAsync(
        string? authorizationHeader,
        string? sessionToken,
        CancellationToken cancellationToken = default);
}
