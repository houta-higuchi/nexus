using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Nexus.Iam.Auth;
using Nexus.Iam.Common;
using Nexus.Iam.Configuration;
using Nexus.Iam.Constants;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.OAuth;

/// <summary>
/// Implements OAuth2/OIDC authorization request validation and authorization code
/// issuance. Clients, redirect URI whitelist and lifetimes come from IAM
/// configuration only; the application registry is never consulted. Sensitive values
/// (codes, challenges, session tokens) are never logged or echoed in errors.
/// </summary>
public class OAuthAuthorizeService : IOAuthAuthorizeService
{
    private const int StateMinLength = 1;
    private const int StateMaxLength = 512;
    private const int NonceMinLength = 1;
    private const int NonceMaxLength = 512;
    private const int DefaultAuthorizationCodeLifetimeSeconds = 60;

    private static readonly Regex CodeChallengePattern = new(
        "^[A-Za-z0-9_-]{43,128}\\z",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private readonly ISsoSessionService _ssoSessionService;
    private readonly IAuthorizationCodeRepository _authorizationCodeRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;

    public OAuthAuthorizeService(
        ISsoSessionService ssoSessionService,
        IAuthorizationCodeRepository authorizationCodeRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options)
    {
        _ssoSessionService = ssoSessionService;
        _authorizationCodeRepository = authorizationCodeRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
    }

    public async Task<OAuthAuthorizeOutcome> AuthorizeAsync(
        OAuthAuthorizeRequest request,
        string? sessionToken,
        string originalAuthorizeUrl,
        CancellationToken cancellationToken = default)
    {
        var oauthOptions = _options.Value.OAuth ?? new OAuthOptions();

        if (string.IsNullOrEmpty(request.ResponseType))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "缺少 response_type 参数。");
        }

        if (!string.Equals(request.ResponseType, "code", StringComparison.Ordinal))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.UnsupportedResponseType,
                "仅支持 response_type=code。");
        }

        if (string.IsNullOrWhiteSpace(request.ClientId))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "缺少 client_id 参数。");
        }

        var client = FindRegisteredClient(oauthOptions, request.ClientId);
        if (client is null)
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidClient,
                "未注册的客户端。");
        }

        if (string.IsNullOrWhiteSpace(request.RedirectUri))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "缺少 redirect_uri 参数。");
        }

        var whitelist = ResolveRedirectWhitelist(oauthOptions, client.ClientId);
        var redirectValidation = RedirectUriValidator.Validate(request.RedirectUri, whitelist);
        if (!redirectValidation.IsValid)
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "redirect_uri 未登记或格式非法。");
        }

        if (string.IsNullOrWhiteSpace(request.State)
            || request.State.Length < StateMinLength
            || request.State.Length > StateMaxLength)
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "state 必填且长度须为 1～512 个字符。");
        }

        if (string.IsNullOrEmpty(request.CodeChallenge)
            || !CodeChallengePattern.IsMatch(request.CodeChallenge))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "code_challenge 必填且须为 43～128 位 base64url 字符。");
        }

        if (!string.Equals(
                request.CodeChallengeMethod,
                IamDomainConstants.CodeChallengeMethodS256,
                StringComparison.Ordinal))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "code_challenge_method 必须为 S256。");
        }

        if (request.Nonce is not null
            && (string.IsNullOrWhiteSpace(request.Nonce)
                || request.Nonce.Length < NonceMinLength
                || request.Nonce.Length > NonceMaxLength))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidRequest,
                "nonce 长度须为 1～512 个字符。");
        }

        if (!TryNormalizeScope(request.Scope, out var scope))
        {
            return OAuthAuthorizeOutcome.Invalid(
                OAuthErrorCodes.InvalidScope,
                "scope 仅允许 openid 与 profile 子集。");
        }

        var activeSession = await _ssoSessionService.GetActiveSessionAsync(
            sessionToken,
            cancellationToken);
        if (activeSession is null)
        {
            return OAuthAuthorizeOutcome.LoginRequired(
                BuildLoginRedirectUrl(oauthOptions.SsoLoginUrl, originalAuthorizeUrl));
        }

        var code = RandomTokenGenerator.GenerateAuthorizationCode();
        var codeHash = CryptoHelpers.Sha256Hex(code);
        var now = DateTime.UtcNow;
        var lifetimeSeconds = ResolveAuthorizationCodeLifetimeSeconds();

        var authorizationCode = new AuthorizationCode(
            Guid.NewGuid(),
            codeHash,
            client.ClientId,
            activeSession.UserId,
            activeSession.SessionId,
            request.RedirectUri!,
            request.CodeChallenge!,
            IamDomainConstants.CodeChallengeMethodS256,
            scope,
            request.Nonce,
            now.AddSeconds(lifetimeSeconds),
            consumedAt: null,
            createdAt: now);

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        await _authorizationCodeRepository.InsertAsync(
            authorizationCode,
            autoSave: false,
            cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        var redirectUrl = AppendAuthorizationParameters(
            request.RedirectUri!,
            code,
            request.State!);

        return OAuthAuthorizeOutcome.CodeIssued(redirectUrl);
    }

    private static OAuthClientOptions? FindRegisteredClient(
        OAuthOptions options,
        string clientId)
    {
        if (options.Clients is null)
        {
            return null;
        }

        foreach (var client in options.Clients)
        {
            if (client is not null
                && string.Equals(client.ClientId, clientId, StringComparison.Ordinal))
            {
                return client;
            }
        }

        return null;
    }

    private static IReadOnlyList<string>? ResolveRedirectWhitelist(
        OAuthOptions options,
        string clientId)
    {
        if (options.RedirectWhitelist is null)
        {
            return null;
        }

        if (options.RedirectWhitelist.TryGetValue(clientId, out var direct))
        {
            return direct;
        }

        foreach (var pair in options.RedirectWhitelist)
        {
            if (string.Equals(pair.Key, clientId, StringComparison.Ordinal))
            {
                return pair.Value;
            }
        }

        return null;
    }

    private static bool TryNormalizeScope(string? scope, out string normalized)
    {
        if (string.IsNullOrWhiteSpace(scope))
        {
            normalized = IamDomainConstants.ScopeOpenId;
            return true;
        }

        var tokens = scope.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length == 0)
        {
            normalized = IamDomainConstants.ScopeOpenId;
            return true;
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<string>(tokens.Length);
        foreach (var token in tokens)
        {
            if (!string.Equals(token, IamDomainConstants.ScopeOpenId, StringComparison.Ordinal)
                && !string.Equals(token, IamDomainConstants.ScopeProfile, StringComparison.Ordinal))
            {
                normalized = string.Empty;
                return false;
            }

            if (seen.Add(token))
            {
                result.Add(token);
            }
        }

        normalized = string.Join(" ", result);
        return true;
    }

    private static string BuildLoginRedirectUrl(
        string ssoLoginUrl,
        string originalAuthorizeUrl)
    {
        var builder = new StringBuilder(ssoLoginUrl);
        if (!ssoLoginUrl.Contains('?', StringComparison.Ordinal))
        {
            builder.Append('?');
        }
        else if (!ssoLoginUrl.EndsWith('?')
                 && !ssoLoginUrl.EndsWith('&'))
        {
            builder.Append('&');
        }

        builder.Append("return_to=");
        builder.Append(Uri.EscapeDataString(originalAuthorizeUrl));
        return builder.ToString();
    }

    private static string AppendAuthorizationParameters(
        string redirectUri,
        string code,
        string state)
    {
        var builder = new StringBuilder(redirectUri);
        if (!redirectUri.Contains('?', StringComparison.Ordinal))
        {
            builder.Append('?');
        }
        else if (!redirectUri.EndsWith('?')
                 && !redirectUri.EndsWith('&'))
        {
            builder.Append('&');
        }

        builder.Append("code=");
        builder.Append(Uri.EscapeDataString(code));
        builder.Append("&state=");
        builder.Append(Uri.EscapeDataString(state));
        return builder.ToString();
    }

    private int ResolveAuthorizationCodeLifetimeSeconds()
    {
        var configured = _options.Value.Auth?.AuthorizationCodeLifetimeSeconds
            ?? DefaultAuthorizationCodeLifetimeSeconds;
        return configured > 0 ? configured : DefaultAuthorizationCodeLifetimeSeconds;
    }
}
