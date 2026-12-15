using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Nexus.Iam.Auth;
using Nexus.Iam.Configuration;
using Nexus.Iam.HttpApi.Common;
using Nexus.Iam.Revocation;

namespace Nexus.Iam.Controllers;

[Route("api/auth")]
public class AuthController : ControllerBase
{
    private const int DefaultSessionLifetimeMinutes = 480;

    private readonly IAuthLoginService _authLoginService;
    private readonly IAuthLogoutService _authLogoutService;
    private readonly IOptions<IamOptions> _options;

    public AuthController(
        IAuthLoginService authLoginService,
        IAuthLogoutService authLogoutService,
        IOptions<IamOptions> options)
    {
        _authLoginService = authLoginService;
        _authLogoutService = authLogoutService;
        _options = options;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(
        [FromBody] LoginRequest? request,
        CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        var authOptions = _options.Value.Auth ?? new AuthOptions();
        var cookieName = string.IsNullOrWhiteSpace(authOptions.CookieName)
            ? "nexus_iam_session"
            : authOptions.CookieName;

        string? existingSessionToken = null;
        if (Request.Cookies.TryGetValue(cookieName, out var existingCookie)
            && !string.IsNullOrWhiteSpace(existingCookie))
        {
            existingSessionToken = existingCookie;
        }

        var outcome = await _authLoginService.LoginAsync(
            request,
            existingSessionToken,
            cancellationToken);

        switch (outcome.Status)
        {
            case LoginStatus.Success:
                if (string.IsNullOrEmpty(outcome.SessionToken)
                    || outcome.RedirectUrl is null)
                {
                    return IamApiResults.InternalError("登录处理失败。");
                }

                var lifetimeMinutes = authOptions.SessionLifetimeMinutes > 0
                    ? authOptions.SessionLifetimeMinutes
                    : DefaultSessionLifetimeMinutes;

                Response.Cookies.Append(
                    cookieName,
                    outcome.SessionToken,
                    new CookieOptions
                    {
                        HttpOnly = true,
                        Secure = authOptions.CookieSecure,
                        SameSite = SameSiteMode.Lax,
                        Path = "/",
                        MaxAge = TimeSpan.FromMinutes(lifetimeMinutes),
                        IsEssential = true
                    });

                return IamApiResults.Ok(new LoginResponse
                {
                    RedirectUrl = outcome.RedirectUrl
                });

            case LoginStatus.ValidationFailed:
                IDictionary<string, string[]>? errors = outcome.Errors is null
                    ? null
                    : outcome.Errors.ToDictionary(
                        pair => pair.Key,
                        pair => pair.Value,
                        StringComparer.Ordinal);
                return IamApiResults.ValidationError(outcome.Message, errors);

            default:
                return IamApiResults.Unauthorized(outcome.Message);
        }
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";

        var authOptions = _options.Value.Auth ?? new AuthOptions();
        var cookieName = string.IsNullOrWhiteSpace(authOptions.CookieName)
            ? "nexus_iam_session"
            : authOptions.CookieName;

        string? sessionToken = null;
        if (Request.Cookies.TryGetValue(cookieName, out var existingCookie)
            && !string.IsNullOrWhiteSpace(existingCookie))
        {
            sessionToken = existingCookie;
        }

        string? authorizationHeader = null;
        if (Request.Headers.TryGetValue("Authorization", out var authorizationValues)
            && authorizationValues.Count == 1)
        {
            authorizationHeader = authorizationValues[0];
        }

        await _authLogoutService.LogoutAsync(
            authorizationHeader,
            sessionToken,
            cancellationToken);

        if (sessionToken is not null)
        {
            Response.Cookies.Append(
                cookieName,
                string.Empty,
                new CookieOptions
                {
                    HttpOnly = true,
                    Secure = authOptions.CookieSecure,
                    SameSite = SameSiteMode.Lax,
                    Path = "/",
                    MaxAge = TimeSpan.Zero,
                    Expires = DateTimeOffset.UnixEpoch,
                    IsEssential = true
                });
        }

        return IamApiResults.Ok();
    }
}
