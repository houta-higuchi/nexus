namespace Nexus.Iam.OAuth;

/// <summary>
/// Validates OAuth2/OIDC authorization requests, resolves the active SSO session,
/// and issues short-lived authorization codes bound to the request and session.
/// </summary>
public interface IOAuthAuthorizeService
{
    Task<OAuthAuthorizeOutcome> AuthorizeAsync(
        OAuthAuthorizeRequest request,
        string? sessionToken,
        string originalAuthorizeUrl,
        CancellationToken cancellationToken = default);
}
