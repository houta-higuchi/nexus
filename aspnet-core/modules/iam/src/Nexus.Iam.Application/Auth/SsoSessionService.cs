using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Auth;

/// <summary>
/// Reads the SSO session by hashing the cookie token and checks that the session is
/// active (not revoked, not expired) and belongs to an existing, enabled user.
/// </summary>
public class SsoSessionService : ISsoSessionService
{
    private readonly ISsoSessionRepository _sessionRepository;
    private readonly IIamUserRepository _userRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public SsoSessionService(
        ISsoSessionRepository sessionRepository,
        IIamUserRepository userRepository,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _sessionRepository = sessionRepository;
        _userRepository = userRepository;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<ActiveSsoSession?> GetActiveSessionAsync(
        string? sessionToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sessionToken))
        {
            return null;
        }

        var tokenHash = CryptoHelpers.Sha256Hex(sessionToken);

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var session = await _sessionRepository.FindByTokenHashAsync(
            tokenHash,
            includeDetails: false,
            cancellationToken);

        if (session is null || !session.IsActive(DateTime.UtcNow))
        {
            await uow.CompleteAsync(cancellationToken);
            return null;
        }

        var user = await _userRepository.FindAsync(
            session.UserId,
            includeDetails: false,
            cancellationToken);

        if (user is null || !user.Enabled)
        {
            await uow.CompleteAsync(cancellationToken);
            return null;
        }

        var activeSession = new ActiveSsoSession
        {
            SessionId = session.Id,
            UserId = user.Id,
            Username = user.Username,
            DisplayName = user.DisplayName,
            CreatedAt = session.CreatedAt,
            ExpiresAt = session.ExpiresAt
        };

        await uow.CompleteAsync(cancellationToken);
        return activeSession;
    }
}
