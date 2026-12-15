using System.Text.Json.Serialization;

namespace Nexus.Iam.OAuth;

/// <summary>
/// Plain JSON profile returned by <c>GET /api/oauth/userinfo</c>.
/// Intentionally not wrapped in the management response envelope.
/// </summary>
public class OAuthUserInfoResponse
{
    [JsonPropertyName("sub")]
    public string Sub { get; init; } = string.Empty;

    [JsonPropertyName("username")]
    public string Username { get; init; } = string.Empty;

    [JsonPropertyName("displayName")]
    public string DisplayName { get; init; } = string.Empty;

    [JsonPropertyName("enabled")]
    public bool Enabled { get; init; }
}
