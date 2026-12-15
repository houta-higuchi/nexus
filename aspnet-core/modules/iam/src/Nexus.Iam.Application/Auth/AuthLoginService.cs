using Microsoft.Extensions.Options;
using Nexus.Iam.Configuration;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Auth;

/// <summary>
/// Validates login input and credentials against persisted users, then creates a
/// 256-bit random SSO session whose SHA-256 hash is stored in the database.
/// Sensitive values (passwords, cookie values, token hashes) are never logged.
/// </summary>
public class AuthLoginService : IAuthLoginService
{
    private const int UsernameMaxLength = 64;
    private const int PasswordMaxLength = 128;
    private const int DefaultSessionLifetimeMinutes = 480;

    private readonly IIamUserRepository _userRepository;
    private readonly ISsoSessionRepository _sessionRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;
    private readonly PasswordHasher _passwordHasher = new();

    public AuthLoginService(
        IIamUserRepository userRepository,
        ISsoSessionRepository sessionRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
    }

    public async Task<LoginOutcome> LoginAsync(
        LoginRequest? request,
        string? existingSessionToken,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateRequest(request, out var returnTo);
        if (errors.Count > 0)
        {
            return LoginOutcome.ValidationFailed("请求参数非法。", errors);
        }

        var username = request!.Username!;
        var password = request.Password!;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var user = await _userRepository.FindByUsernameAsync(
            username,
            includeDetails: false,
            cancellationToken);

        if (user is null
            || !user.Enabled
            || !_passwordHasher.Verify(password, user.PasswordHash))
        {
            await uow.CompleteAsync(cancellationToken);
            return LoginOutcome.InvalidCredentials(LoginFailureMessages.GenericMessage);
        }

        if (!string.IsNullOrWhiteSpace(existingSessionToken))
        {
            var oldTokenHash = CryptoHelpers.Sha256Hex(existingSessionToken);
            var oldSession = await _sessionRepository.FindByTokenHashAsync(
                oldTokenHash,
                includeDetails: false,
                cancellationToken);
            if (oldSession is not null)
            {
                await _sessionRepository.DeleteAsync(
                    oldSession,
                    autoSave: false,
                    cancellationToken);
            }
        }

        var sessionToken = RandomTokenGenerator.GenerateSessionToken();
        var sessionTokenHash = CryptoHelpers.Sha256Hex(sessionToken);
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(ResolveSessionLifetimeMinutes());

        var session = new SsoSession(
            Guid.NewGuid(),
            user.Id,
            sessionTokenHash,
            expiresAt,
            revokedAt: null,
            createdAt: now);

        await _sessionRepository.InsertAsync(session, autoSave: false, cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return LoginOutcome.Success(returnTo!, sessionToken);
    }

    private Dictionary<string, string[]> ValidateRequest(
        LoginRequest? request,
        out string? returnTo)
    {
        returnTo = request?.ReturnTo;
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (request is null)
        {
            errors["username"] = new[] { "用户名不能为空。" };
            errors["password"] = new[] { "密码不能为空。" };
            errors["returnTo"] = new[] { "returnTo 不能为空。" };
            return errors;
        }

        if (string.IsNullOrWhiteSpace(request.Username)
            || request.Username.Length > UsernameMaxLength)
        {
            errors["username"] = new[] { "用户名不能为空且长度不能超过 64 个字符。" };
        }

        if (string.IsNullOrEmpty(request.Password)
            || request.Password.Length > PasswordMaxLength)
        {
            errors["password"] = new[] { "密码不能为空且长度不能超过 128 个字符。" };
        }

        var returnToValidation = ReturnToValidator.Validate(
            request.ReturnTo,
            _options.Value.OAuth?.Issuer);
        if (!returnToValidation.IsValid)
        {
            errors["returnTo"] = returnToValidation.Errors
                .Select(error => error.Message)
                .ToArray();
        }

        return errors;
    }

    private int ResolveSessionLifetimeMinutes()
    {
        var configured = _options.Value.Auth?.SessionLifetimeMinutes ?? DefaultSessionLifetimeMinutes;
        return configured > 0 ? configured : DefaultSessionLifetimeMinutes;
    }
}
