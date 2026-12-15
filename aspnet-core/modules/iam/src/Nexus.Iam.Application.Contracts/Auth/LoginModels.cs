namespace Nexus.Iam.Auth;

/// <summary>
/// Request payload for <c>POST /api/auth/login</c>.
/// </summary>
public class LoginRequest
{
    public string? Username { get; set; }

    public string? Password { get; set; }

    public string? ReturnTo { get; set; }
}

/// <summary>
/// Response data for a successful login.
/// </summary>
public class LoginResponse
{
    public string RedirectUrl { get; set; } = string.Empty;
}

public enum LoginStatus
{
    Success,
    ValidationFailed,
    InvalidCredentials
}

/// <summary>
/// Result of a login attempt. Never carries password material; <see cref="SessionToken"/>
/// is the raw session token only used to emit the session cookie and must not be logged.
/// </summary>
public sealed class LoginOutcome
{
    public LoginStatus Status { get; init; }

    public string Message { get; init; } = string.Empty;

    public string? RedirectUrl { get; init; }

    public string? SessionToken { get; init; }

    public IReadOnlyDictionary<string, string[]>? Errors { get; init; }

    public static LoginOutcome Success(string redirectUrl, string sessionToken)
    {
        return new LoginOutcome
        {
            Status = LoginStatus.Success,
            Message = "ok",
            RedirectUrl = redirectUrl,
            SessionToken = sessionToken
        };
    }

    public static LoginOutcome ValidationFailed(
        string message,
        IReadOnlyDictionary<string, string[]> errors)
    {
        return new LoginOutcome
        {
            Status = LoginStatus.ValidationFailed,
            Message = message,
            Errors = errors
        };
    }

    public static LoginOutcome InvalidCredentials(string message)
    {
        return new LoginOutcome
        {
            Status = LoginStatus.InvalidCredentials,
            Message = message
        };
    }
}

/// <summary>
/// Validated SSO session context returned to callers such as the OAuth authorize endpoint.
/// </summary>
public sealed class ActiveSsoSession
{
    public Guid SessionId { get; init; }

    public Guid UserId { get; init; }

    public string Username { get; init; } = string.Empty;

    public string DisplayName { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public DateTime ExpiresAt { get; init; }
}
