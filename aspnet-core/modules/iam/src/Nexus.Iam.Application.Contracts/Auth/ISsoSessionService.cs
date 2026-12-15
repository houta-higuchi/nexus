namespace Nexus.Iam.Auth;

/// <summary>
/// Reads and validates the SSO session cookie value. Missing, expired, revoked,
/// unknown or otherwise invalid sessions are treated as unauthenticated (null).
/// </summary>
public interface ISsoSessionService
{
    Task<ActiveSsoSession?> GetActiveSessionAsync(
        string? sessionToken,
        CancellationToken cancellationToken = default);
}
