using System.Globalization;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Iam.Common;
using Nexus.Iam.OAuth;

namespace Nexus.Iam.Security;

/// <summary>
/// ASP.NET Core authentication handler for the <c>IamBearer</c> scheme. It accepts
/// only a single <c>Authorization: Bearer &lt;jwt&gt;</c> header carrying a valid
/// JWT access token. Challenge responses use a consistent 401 format: OAuth error
/// JSON for <c>/api/oauth/*</c> endpoints (userinfo) and the unified API error
/// envelope for protected management APIs, always with
/// <c>WWW-Authenticate: Bearer error="invalid_token"</c> and <c>Cache-Control: no-store</c>.
/// </summary>
public sealed class IamBearerAuthenticationHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    private const string InvalidTokenError = "invalid_token";
    private const string InvalidTokenHeader = "Bearer error=\"invalid_token\"";

    private readonly IAccessTokenAuthenticationService _authenticationService;

    public IamBearerAuthenticationHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder,
        IAccessTokenAuthenticationService authenticationService)
        : base(options, logger, encoder)
    {
        _authenticationService = authenticationService;
    }

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("Authorization", out var headerValues)
            || headerValues.Count == 0)
        {
            return AuthenticateResult.NoResult();
        }

        if (headerValues.Count > 1)
        {
            return AuthenticateResult.Fail(InvalidTokenError);
        }

        var headerValue = headerValues[0];
        if (string.IsNullOrEmpty(headerValue))
        {
            return AuthenticateResult.NoResult();
        }

        const string bearerPrefix = "Bearer ";
        if (!headerValue.StartsWith(bearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return AuthenticateResult.NoResult();
        }

        var token = headerValue[bearerPrefix.Length..].Trim();
        if (token.Length == 0 || token.Any(char.IsWhiteSpace))
        {
            return AuthenticateResult.Fail(InvalidTokenError);
        }

        var user = await _authenticationService.AuthenticateAsync(
            token,
            Context.RequestAborted);
        if (user is null)
        {
            return AuthenticateResult.Fail(InvalidTokenError);
        }

        var claims = new List<Claim>
        {
            new Claim("sub", user.UserId.ToString()),
            new Claim("username", user.Username),
            new Claim("displayName", user.DisplayName),
            new Claim("enabled", user.Enabled ? "true" : "false"),
            new Claim("client_id", user.ClientId),
            new Claim("sid", user.SessionId),
            new Claim("jti", user.Jti),
            new Claim("ver", user.TokenVersion.ToString(CultureInfo.InvariantCulture))
        };

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, Scheme.Name);

        Context.Items[IamBearerAuthenticationDefaults.AuthenticatedUserItemKey] = user;
        return AuthenticateResult.Success(ticket);
    }

    protected override async Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        if (Response.HasStarted)
        {
            return;
        }

        Response.StatusCode = StatusCodes.Status401Unauthorized;
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["WWW-Authenticate"] = InvalidTokenHeader;
        Response.ContentType = "application/json";

        var isOAuthEndpoint = Request.Path.StartsWithSegments(
            "/api/oauth",
            StringComparison.OrdinalIgnoreCase);

        object responseBody = isOAuthEndpoint
            ? OAuthErrorResponse.Create(
                OAuthErrorCodes.InvalidToken,
                "访问令牌无效或已失效。")
            : ApiResponse.Fail(
                IamErrorCodes.Unauthorized,
                "未认证或访问令牌无效（invalid_token）。");

        var payload = JsonSerializer.Serialize(responseBody);
        await Response.WriteAsync(payload, Context.RequestAborted);
    }
}
