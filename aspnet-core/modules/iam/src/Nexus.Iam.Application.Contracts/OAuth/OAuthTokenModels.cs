using System.Text.Json.Serialization;

namespace Nexus.Iam.OAuth;

/// <summary>
/// Parsed <c>application/x-www-form-urlencoded</c> fields for
/// <c>POST /api/oauth/token</c>: <c>grant_type</c>, <c>code</c>,
/// <c>redirect_uri</c>, <c>client_id</c> and <c>code_verifier</c>.
/// A <c>null</c> value means the field was absent.
/// </summary>
public class OAuthTokenRequest
{
    public string? GrantType { get; init; }

    public string? Code { get; init; }

    public string? RedirectUri { get; init; }

    public string? ClientId { get; init; }

    public string? CodeVerifier { get; init; }
}

/// <summary>
/// Successful token endpoint response. Both JWT tokens are HS256 signed:
/// the access token carries <c>token_use=access</c> and the id token carries
/// <c>token_use=id</c> with an <c>at_hash</c> bound to the access token.
/// No refresh token is issued.
/// </summary>
public class OAuthTokenResponse
{
    [JsonPropertyName("access_token")]
    public string AccessToken { get; init; } = string.Empty;

    [JsonPropertyName("id_token")]
    public string IdToken { get; init; } = string.Empty;

    [JsonPropertyName("token_type")]
    public string TokenType { get; init; } = "Bearer";

    [JsonPropertyName("expires_in")]
    public int ExpiresIn { get; init; }

    [JsonPropertyName("scope")]
    public string Scope { get; init; } = string.Empty;
}

public enum OAuthTokenStatus
{
    Success,
    Error
}

/// <summary>
/// Result of a token exchange. Error outcomes only carry an OAuth error code and
/// a fixed description; they never echo request secrets or tokens.
/// </summary>
public sealed class OAuthTokenOutcome
{
    public OAuthTokenStatus Status { get; init; }

    public OAuthTokenResponse? Token { get; init; }

    public string? Error { get; init; }

    public string? ErrorDescription { get; init; }

    public static OAuthTokenOutcome Success(OAuthTokenResponse token)
    {
        return new OAuthTokenOutcome
        {
            Status = OAuthTokenStatus.Success,
            Token = token
        };
    }

    public static OAuthTokenOutcome Failure(string error, string errorDescription)
    {
        return new OAuthTokenOutcome
        {
            Status = OAuthTokenStatus.Error,
            Error = error,
            ErrorDescription = errorDescription
        };
    }
}
