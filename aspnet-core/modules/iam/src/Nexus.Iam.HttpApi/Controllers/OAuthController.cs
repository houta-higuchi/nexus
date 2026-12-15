using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Nexus.Iam.Common;
using Nexus.Iam.Configuration;
using Nexus.Iam.HttpApi.Common;
using Nexus.Iam.OAuth;
using Nexus.Iam.Security;

namespace Nexus.Iam.Controllers;

[Route("api/oauth")]
public class OAuthController : ControllerBase
{
    private readonly IOAuthAuthorizeService _authorizeService;
    private readonly IOAuthTokenService _tokenService;
    private readonly IOptions<IamOptions> _options;

    public OAuthController(
        IOAuthAuthorizeService authorizeService,
        IOAuthTokenService tokenService,
        IOptions<IamOptions> options)
    {
        _authorizeService = authorizeService;
        _tokenService = tokenService;
        _options = options;
    }

    [HttpGet("authorize")]
    public async Task<IActionResult> Authorize(CancellationToken cancellationToken)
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

        var request = new OAuthAuthorizeRequest
        {
            ResponseType = GetQueryValue("response_type"),
            ClientId = GetQueryValue("client_id"),
            RedirectUri = GetQueryValue("redirect_uri"),
            State = GetQueryValue("state"),
            Nonce = GetQueryValue("nonce"),
            CodeChallenge = GetQueryValue("code_challenge"),
            CodeChallengeMethod = GetQueryValue("code_challenge_method"),
            Scope = GetQueryValue("scope")
        };

        var outcome = await _authorizeService.AuthorizeAsync(
            request,
            sessionToken,
            BuildOriginalAuthorizeUrl(),
            cancellationToken);

        return outcome.Status switch
        {
            OAuthAuthorizeStatus.LoginRequired => Redirect(outcome.LoginRedirectUrl!),
            OAuthAuthorizeStatus.CodeIssued => Redirect(outcome.RedirectUrl!),
            _ => IamApiResults.OAuthError(outcome.Error!, outcome.ErrorDescription!)
        };
    }

    [HttpPost("token")]
    public async Task<IActionResult> Token(CancellationToken cancellationToken)
    {
        Response.Headers["Cache-Control"] = "no-store";
        Response.Headers["Pragma"] = "no-cache";

        if (!Request.HasFormContentType)
        {
            return IamApiResults.OAuthError(
                OAuthErrorCodes.InvalidRequest,
                "令牌请求必须使用 application/x-www-form-urlencoded 表单。");
        }

        IFormCollection form;
        try
        {
            form = await Request.ReadFormAsync(cancellationToken);
        }
        catch (InvalidDataException)
        {
            return IamApiResults.OAuthError(
                OAuthErrorCodes.InvalidRequest,
                "无法解析令牌请求表单。");
        }

        var request = new OAuthTokenRequest
        {
            GrantType = GetFormValue(form, "grant_type"),
            Code = GetFormValue(form, "code"),
            RedirectUri = GetFormValue(form, "redirect_uri"),
            ClientId = GetFormValue(form, "client_id"),
            CodeVerifier = GetFormValue(form, "code_verifier")
        };

        var outcome = await _tokenService.ExchangeAsync(request, cancellationToken);
        if (outcome.Status == OAuthTokenStatus.Success)
        {
            return new JsonResult(outcome.Token)
            {
                StatusCode = StatusCodes.Status200OK
            };
        }

        return IamApiResults.OAuthError(
            outcome.Error ?? OAuthErrorCodes.InvalidRequest,
            outcome.ErrorDescription ?? "令牌请求失败。");
    }

    [HttpGet("userinfo")]
    [Authorize(AuthenticationSchemes = IamBearerAuthenticationDefaults.SchemeName)]
    public IActionResult UserInfo()
    {
        Response.Headers["Cache-Control"] = "no-store";

        if (HttpContext.Items.TryGetValue(
                IamBearerAuthenticationDefaults.AuthenticatedUserItemKey,
                out var item)
            && item is IamAuthenticatedUser user)
        {
            return new JsonResult(new OAuthUserInfoResponse
            {
                Sub = user.UserId.ToString(),
                Username = user.Username,
                DisplayName = user.DisplayName,
                Enabled = user.Enabled
            })
            {
                StatusCode = StatusCodes.Status200OK
            };
        }

        Response.Headers["WWW-Authenticate"] = "Bearer error=\"invalid_token\"";
        return IamApiResults.OAuthError(
            OAuthErrorCodes.InvalidToken,
            "访问令牌无效或已失效。",
            StatusCodes.Status401Unauthorized);
    }

    private string? GetQueryValue(string name)
    {
        if (!Request.Query.TryGetValue(name, out var values))
        {
            return null;
        }

        return values.Count == 0 ? string.Empty : values[0];
    }

    private static string? GetFormValue(IFormCollection form, string name)
    {
        if (!form.TryGetValue(name, out var values))
        {
            return null;
        }

        return values.Count == 0 ? string.Empty : values[0];
    }

    private string BuildOriginalAuthorizeUrl()
    {
        return $"{Request.Scheme}://{Request.Host}{Request.PathBase}{Request.Path}{Request.QueryString}";
    }
}
