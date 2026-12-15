using Microsoft.Extensions.Options;
using Nexus.Iam.Configuration;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.OAuth;

/// <summary>
/// Validates JWT access tokens for Bearer authentication. Checks the fixed HS256
/// signature, header type, issuer, audience/client binding, expiry and required
/// claims, then verifies the user still exists and is enabled with a matching
/// TokenVersion and that the jti has not been revoked. SSO session records are
/// intentionally not consulted so logout does not broadcast across applications.
/// </summary>
public class OAuthAccessTokenAuthenticationService : IAccessTokenAuthenticationService
{
    private readonly IIamUserRepository _userRepository;
    private readonly IRevokedTokenRepository _revokedTokenRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;

    public OAuthAccessTokenAuthenticationService(
        IIamUserRepository userRepository,
        IRevokedTokenRepository revokedTokenRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options)
    {
        _userRepository = userRepository;
        _revokedTokenRepository = revokedTokenRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
    }

    public async Task<IamAuthenticatedUser?> AuthenticateAsync(
        string? accessToken,
        CancellationToken cancellationToken = default)
    {
        var validator = new JwtTokenValidator(_options.Value);
        var validation = validator.ValidateAccessToken(accessToken);
        if (!validation.IsValid
            || string.IsNullOrWhiteSpace(validation.Jti)
            || !Guid.TryParse(validation.Subject, out var userId))
        {
            return null;
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var user = await _userRepository.FindAsync(
            userId,
            includeDetails: false,
            cancellationToken);

        var jti = validation.Jti!;
        var jtiHash = CryptoHelpers.Sha256Hex(jti);
        var isRevoked = await _revokedTokenRepository.IsJtiRevokedAsync(
            jtiHash,
            cancellationToken);

        var rulesResult = TokenValidationRules.Validate(new TokenValidationContext
        {
            UserExists = user is not null,
            UserEnabled = user?.Enabled ?? false,
            UserTokenVersion = user?.TokenVersion ?? 0,
            TokenVersion = validation.TokenVersion ?? 0,
            Jti = jti,
            RevokedJtiHashes = isRevoked ? new[] { jtiHash } : Array.Empty<string>()
        });

        if (!rulesResult.IsValid || user is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return null;
        }

        var authenticatedUser = new IamAuthenticatedUser
        {
            UserId = user.Id,
            Username = user.Username,
            DisplayName = user.DisplayName,
            Enabled = user.Enabled,
            ClientId = validation.ClientId ?? string.Empty,
            SessionId = validation.SessionId ?? string.Empty,
            Jti = jti,
            TokenVersion = user.TokenVersion
        };

        await uow.CompleteAsync(cancellationToken);
        return authenticatedUser;
    }
}
