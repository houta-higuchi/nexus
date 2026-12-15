using System.Text.Json.Serialization;

namespace Nexus.Iam.Common;

public static class OAuthErrorCodes
{
    public const string InvalidRequest = "invalid_request";
    public const string InvalidClient = "invalid_client";
    public const string InvalidGrant = "invalid_grant";
    public const string UnsupportedGrantType = "unsupported_grant_type";
    public const string UnsupportedResponseType = "unsupported_response_type";
    public const string InvalidScope = "invalid_scope";
    public const string InvalidToken = "invalid_token";
}

public class OAuthErrorResponse
{
    [JsonPropertyName("error")]
    public string Error { get; set; } = OAuthErrorCodes.InvalidRequest;

    [JsonPropertyName("error_description")]
    public string ErrorDescription { get; set; } = string.Empty;

    public static OAuthErrorResponse Create(string error, string errorDescription)
    {
        return new OAuthErrorResponse
        {
            Error = error,
            ErrorDescription = errorDescription
        };
    }
}
