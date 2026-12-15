namespace Nexus.Iam.Auth;

/// <summary>
/// Credential login against persisted IAM users, creating a hashed SSO session.
/// </summary>
public interface IAuthLoginService
{
    Task<LoginOutcome> LoginAsync(
        LoginRequest? request,
        string? existingSessionToken,
        CancellationToken cancellationToken = default);
}
