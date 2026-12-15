using System.Text.Json;
using Microsoft.Extensions.Options;
using Nexus.Iam.Configuration;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Revocation;

/// <summary>
/// Implements idempotent logout. When a valid, unexpired JWT access token is
/// presented, its jti SHA-256 hash is recorded in <c>iam_revoked_tokens</c> so
/// subsequent token validation rejects it immediately. When an SSO session cookie
/// is presented, the matching session is revoked. Other clients' access tokens are
/// never revoked (no cross-application single logout); expired revocation records
/// are cleaned up opportunistically on this write path without any background job.
/// Sensitive values (tokens, cookies, signing material) are never logged or
/// reflected in results.
/// </summary>
public class AuthLogoutService : IAuthLogoutService
{
    private const string BearerPrefix = "Bearer ";

    private readonly ISsoSessionRepository _sessionRepository;
    private readonly IRevokedTokenRepository _revokedTokenRepository;
    private readonly IIamUserRepository _userRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;

    public AuthLogoutService(
        ISsoSessionRepository sessionRepository,
        IRevokedTokenRepository revokedTokenRepository,
        IIamUserRepository userRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options)
    {
        _sessionRepository = sessionRepository;
        _revokedTokenRepository = revokedTokenRepository;
        _userRepository = userRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
    }

    public async Task LogoutAsync(
        string? authorizationHeader,
        string? sessionToken,
        CancellationToken cancellationToken = default)
    {
        var accessToken = ExtractBearerToken(authorizationHeader);

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        var now = DateTime.UtcNow;

        if (!string.IsNullOrWhiteSpace(sessionToken))
        {
            var sessionTokenHash = CryptoHelpers.Sha256Hex(sessionToken!);
            var session = await _sessionRepository.FindByTokenHashAsync(
                sessionTokenHash,
                includeDetails: false,
                cancellationToken);
            if (session is not null && session.IsActive(now))
            {
                session.Revoke(now);
                await _sessionRepository.UpdateAsync(session, autoSave: false, cancellationToken);
            }
        }

        if (accessToken is not null)
        {
            await RevokeAccessTokenIfValidAsync(accessToken, now, cancellationToken);
        }

        await _revokedTokenRepository.DeleteExpiredAsync(now, cancellationToken);
        await uow.CompleteAsync(cancellationToken);
    }

    private async Task RevokeAccessTokenIfValidAsync(
        string accessToken,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var validation = new JwtTokenValidator(_options.Value).ValidateAccessToken(accessToken);
        if (!validation.IsValid
            || string.IsNullOrWhiteSpace(validation.Jti)
            || string.IsNullOrWhiteSpace(validation.ClientId)
            || !Guid.TryParse(validation.Subject, out var userId))
        {
            return;
        }

        if (!TryReadExpirationUnixSeconds(accessToken, out var expiresAtSeconds))
        {
            return;
        }

        var user = await _userRepository.FindAsync(
            userId,
            includeDetails: false,
            cancellationToken);
        if (user is null)
        {
            return;
        }

        var jtiHash = CryptoHelpers.Sha256Hex(validation.Jti!);
        var existing = await _revokedTokenRepository.FindByJtiHashAsync(
            jtiHash,
            includeDetails: false,
            cancellationToken);
        if (existing is not null)
        {
            return;
        }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(expiresAtSeconds).UtcDateTime;
        var revokedToken = new RevokedToken(
            Guid.NewGuid(),
            jtiHash,
            userId,
            validation.ClientId!,
            expiresAt,
            now,
            now);

        await _revokedTokenRepository.InsertAsync(
            revokedToken,
            autoSave: false,
            cancellationToken);
    }

    private static string? ExtractBearerToken(string? authorizationHeader)
    {
        if (string.IsNullOrWhiteSpace(authorizationHeader))
        {
            return null;
        }

        var header = authorizationHeader!.Trim();
        if (!header.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = header[BearerPrefix.Length..].Trim();
        return token.Length == 0 ? null : token;
    }

    private static bool TryReadExpirationUnixSeconds(string accessToken, out long expiresAtSeconds)
    {
        expiresAtSeconds = 0;
        var parts = accessToken.Split('.');
        if (parts.Length != 3
            || !CryptoHelpers.TryBase64UrlDecode(parts[1], out var payloadBytes))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(payloadBytes);
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("exp", out var expProperty)
                || expProperty.ValueKind != JsonValueKind.Number
                || !expProperty.TryGetInt64(out expiresAtSeconds))
            {
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
