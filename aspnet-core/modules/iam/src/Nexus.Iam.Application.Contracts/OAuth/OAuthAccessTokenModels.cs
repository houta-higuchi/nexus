namespace Nexus.Iam.OAuth;

/// <summary>
/// Verified identity derived from a valid JWT access token. Contains only the
/// non-sensitive profile fields needed by authenticated endpoints.
/// </summary>
public sealed class IamAuthenticatedUser
{
    public Guid UserId { get; init; }

    public string Username { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public bool Enabled { get; init; }

    public string ClientId { get; init; } = string.Empty;

    public string SessionId { get; init; } = string.Empty;

    public string Jti { get; init; } = string.Empty;

    public int TokenVersion { get; init; }
}
