using Microsoft.Extensions.Options;
using Nexus.Iam.Common;
using Nexus.Iam.Configuration;
using Nexus.Iam.Constants;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.OAuth;

/// <summary>
/// Implements the OAuth2/OIDC authorization code token exchange. An authorization
/// code is validated (unconsumed, unexpired, bound to client, redirect_uri, user,
/// session and PKCE challenge), then atomically consumed inside a transaction
/// before JWT tokens are issued. Error outcomes never echo codes, verifiers,
/// session tokens or signing material.
/// </summary>
public class OAuthTokenService : IOAuthTokenService
{
    private const string AuthorizationCodeGrantType = "authorization_code";
    private const string InvalidGrantDescription = "授权码无效、已使用、已过期或校验失败。";

    private readonly IAuthorizationCodeRepository _authorizationCodeRepository;
    private readonly ISsoSessionRepository _ssoSessionRepository;
    private readonly IIamUserRepository _userRepository;
    private readonly IAuthorizationCodeConsumptionService _consumptionService;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;

    public OAuthTokenService(
        IAuthorizationCodeRepository authorizationCodeRepository,
        ISsoSessionRepository ssoSessionRepository,
        IIamUserRepository userRepository,
        IAuthorizationCodeConsumptionService consumptionService,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options)
    {
        _authorizationCodeRepository = authorizationCodeRepository;
        _ssoSessionRepository = ssoSessionRepository;
        _userRepository = userRepository;
        _consumptionService = consumptionService;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
    }

    public async Task<OAuthTokenOutcome> ExchangeAsync(
        OAuthTokenRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.InvalidRequest,
                "缺少令牌请求。");
        }

        var oauthOptions = _options.Value.OAuth ?? new OAuthOptions();

        if (string.IsNullOrWhiteSpace(request.GrantType))
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.InvalidRequest,
                "缺少 grant_type 参数。");
        }

        if (!string.Equals(
                request.GrantType,
                AuthorizationCodeGrantType,
                StringComparison.Ordinal))
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.UnsupportedGrantType,
                "仅支持 grant_type=authorization_code。");
        }

        if (string.IsNullOrWhiteSpace(request.ClientId))
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.InvalidRequest,
                "缺少 client_id 参数。");
        }

        var client = FindRegisteredClient(oauthOptions, request.ClientId);
        if (client is null)
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.InvalidClient,
                "未注册的客户端。");
        }

        if (string.IsNullOrWhiteSpace(request.Code)
            || string.IsNullOrWhiteSpace(request.RedirectUri)
            || string.IsNullOrWhiteSpace(request.CodeVerifier))
        {
            return OAuthTokenOutcome.Failure(
                OAuthErrorCodes.InvalidRequest,
                "缺少令牌请求必需参数。");
        }

        var whitelist = ResolveRedirectWhitelist(oauthOptions, client.ClientId);
        var redirectValidation = RedirectUriValidator.Validate(
            request.RedirectUri,
            whitelist);
        if (!redirectValidation.IsValid)
        {
            return InvalidGrant();
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var outcome = await ExchangeInTransactionAsync(request, cancellationToken);
        if (outcome.Status == OAuthTokenStatus.Success)
        {
            await uow.CompleteAsync(cancellationToken);
        }

        return outcome;
    }

    private async Task<OAuthTokenOutcome> ExchangeInTransactionAsync(
        OAuthTokenRequest request,
        CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var codeHash = CryptoHelpers.Sha256Hex(request.Code!);
        var authorizationCode = await _authorizationCodeRepository.FindByCodeHashAsync(
            codeHash,
            includeDetails: false,
            cancellationToken);

        if (authorizationCode is null
            || !authorizationCode.IsUsable(now)
            || !string.Equals(
                authorizationCode.ClientId,
                request.ClientId,
                StringComparison.Ordinal)
            || !string.Equals(
                authorizationCode.RedirectUri,
                request.RedirectUri,
                StringComparison.Ordinal)
            || !string.Equals(
                authorizationCode.CodeChallengeMethod,
                IamDomainConstants.CodeChallengeMethodS256,
                StringComparison.Ordinal)
            || !PkceHelpers.VerifyS256(request.CodeVerifier, authorizationCode.CodeChallenge))
        {
            return InvalidGrant();
        }

        var session = await _ssoSessionRepository.FindAsync(
            authorizationCode.SessionId,
            includeDetails: false,
            cancellationToken);
        if (session is null
            || session.UserId != authorizationCode.UserId
            || !session.IsActive(now))
        {
            return InvalidGrant();
        }

        var user = await _userRepository.FindAsync(
            authorizationCode.UserId,
            includeDetails: false,
            cancellationToken);
        if (user is null || !user.Enabled)
        {
            return InvalidGrant();
        }

        var consumed = await _consumptionService.TryConsumeAsync(
            authorizationCode.Id,
            now,
            cancellationToken);
        if (!consumed)
        {
            return InvalidGrant();
        }

        var tokenService = new JwtTokenService(_options.Value);
        var issued = tokenService.IssueTokens(new JwtTokenIssueRequest
        {
            UserId = user.Id,
            Username = user.Username,
            DisplayName = user.DisplayName,
            ClientId = authorizationCode.ClientId,
            SessionId = authorizationCode.SessionId,
            Scope = authorizationCode.Scope,
            TokenVersion = user.TokenVersion,
            Nonce = authorizationCode.Nonce,
            AuthTime = ToUtcOffset(session.CreatedAt)
        });

        return OAuthTokenOutcome.Success(new OAuthTokenResponse
        {
            AccessToken = issued.AccessToken,
            IdToken = issued.IdToken,
            TokenType = "Bearer",
            ExpiresIn = issued.ExpiresIn,
            Scope = authorizationCode.Scope
        });
    }

    private static OAuthTokenOutcome InvalidGrant()
    {
        return OAuthTokenOutcome.Failure(
            OAuthErrorCodes.InvalidGrant,
            InvalidGrantDescription);
    }

    private static DateTimeOffset ToUtcOffset(DateTime value)
    {
        var utc = value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

        return new DateTimeOffset(utc);
    }

    private static OAuthClientOptions? FindRegisteredClient(
        OAuthOptions options,
        string? clientId)
    {
        if (options.Clients is null || clientId is null)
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
}
