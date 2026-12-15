namespace Nexus.Iam.OAuth;

/// <summary>
/// Authenticates a JWT access token presented as a Bearer credential. Validates
/// signature, claims, user state and jti revocation without consulting SSO
/// session records.
/// </summary>
public interface IAccessTokenAuthenticationService
{
    Task<IamAuthenticatedUser?> AuthenticateAsync(
        string? accessToken,
        CancellationToken cancellationToken = default);
}
