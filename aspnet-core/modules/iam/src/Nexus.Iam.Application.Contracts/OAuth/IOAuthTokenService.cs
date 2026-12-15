namespace Nexus.Iam.OAuth;

/// <summary>
/// Exchanges a single-use authorization code plus PKCE verifier for a signed
/// JWT access token and id token.
/// </summary>
public interface IOAuthTokenService
{
    Task<OAuthTokenOutcome> ExchangeAsync(
        OAuthTokenRequest request,
        CancellationToken cancellationToken = default);
}
