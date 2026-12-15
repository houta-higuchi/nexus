namespace Nexus.Iam.OAuth;

/// <summary>
/// Parsed query parameters for <c>GET /api/oauth/authorize</c>. A <c>null</c>
/// value means the parameter was absent; an empty string means it was present
/// without a value.
/// </summary>
public class OAuthAuthorizeRequest
{
    public string? ResponseType { get; init; }

    public string? ClientId { get; init; }

    public string? RedirectUri { get; init; }

    public string? State { get; init; }

    public string? Nonce { get; init; }

    public string? CodeChallenge { get; init; }

    public string? CodeChallengeMethod { get; init; }

    public string? Scope { get; init; }
}

public enum OAuthAuthorizeStatus
{
    InvalidRequest,
    LoginRequired,
    CodeIssued
}

/// <summary>
/// Result of an authorization request. Values never contain tokens or secrets;
/// <see cref="RedirectUrl"/> carries the opaque authorization code only.
/// </summary>
public sealed class OAuthAuthorizeOutcome
{
    public OAuthAuthorizeStatus Status { get; init; }

    public string? Error { get; init; }

    public string? ErrorDescription { get; init; }

    public string? LoginRedirectUrl { get; init; }

    public string? RedirectUrl { get; init; }

    public static OAuthAuthorizeOutcome Invalid(string error, string errorDescription)
    {
        return new OAuthAuthorizeOutcome
        {
            Status = OAuthAuthorizeStatus.InvalidRequest,
            Error = error,
            ErrorDescription = errorDescription
        };
    }

    public static OAuthAuthorizeOutcome LoginRequired(string loginRedirectUrl)
    {
        return new OAuthAuthorizeOutcome
        {
            Status = OAuthAuthorizeStatus.LoginRequired,
            LoginRedirectUrl = loginRedirectUrl
        };
    }

    public static OAuthAuthorizeOutcome CodeIssued(string redirectUrl)
    {
        return new OAuthAuthorizeOutcome
        {
            Status = OAuthAuthorizeStatus.CodeIssued,
            RedirectUrl = redirectUrl
        };
    }
}
