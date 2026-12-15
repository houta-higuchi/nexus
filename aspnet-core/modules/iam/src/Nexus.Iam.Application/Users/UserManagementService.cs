using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Users;

/// <summary>
/// Implements user management with field-level validation, transactional writes
/// and immediate lifecycle invalidation of sessions and unused authorization codes.
/// Password material is never returned or logged.
/// </summary>
public class UserManagementService : IUserManagementService
{
    private readonly IIamUserRepository _userRepository;
    private readonly ISsoSessionRepository _sessionRepository;
    private readonly IAuthorizationCodeRepository _authorizationCodeRepository;
    private readonly IRevokedTokenRepository _revokedTokenRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly PasswordHasher _passwordHasher = new();

    public UserManagementService(
        IIamUserRepository userRepository,
        ISsoSessionRepository sessionRepository,
        IAuthorizationCodeRepository authorizationCodeRepository,
        IRevokedTokenRepository revokedTokenRepository,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _userRepository = userRepository;
        _sessionRepository = sessionRepository;
        _authorizationCodeRepository = authorizationCodeRepository;
        _revokedTokenRepository = revokedTokenRepository;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<UserListOutcome> GetListAsync(
        int? page,
        int? pageSize,
        string? keyword,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateList(page, pageSize, keyword);
        if (errors.Count > 0)
        {
            return UserListOutcome.ValidationFailed(errors);
        }

        var effectivePage = page ?? InputValidators.DefaultPage;
        var effectivePageSize = pageSize ?? InputValidators.DefaultPageSize;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var queryable = await _userRepository.GetQueryableAsync();
        if (!string.IsNullOrEmpty(keyword))
        {
            var loweredKeyword = keyword.ToLowerInvariant();
            queryable = queryable.Where(
                user => user.Username.ToLower().Contains(loweredKeyword));
        }

        var total = await _userRepository.AsyncExecuter.CountAsync(
            queryable,
            cancellationToken);
        var orderedQueryable = queryable
            .OrderByDescending(user => user.CreatedAt)
            .ThenBy(user => user.Id)
            .Skip((effectivePage - 1) * effectivePageSize)
            .Take(effectivePageSize);
        var users = await _userRepository.AsyncExecuter.ToListAsync(
            orderedQueryable,
            cancellationToken);

        await uow.CompleteAsync(cancellationToken);

        return UserListOutcome.Success(new UserListResult
        {
            Items = users.Select(MapToDto).ToList(),
            Total = total,
            Page = effectivePage,
            PageSize = effectivePageSize
        });
    }

    public async Task<UserOutcome> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var user = await _userRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return user is null
            ? UserOutcome.NotFound()
            : UserOutcome.Success(MapToDto(user));
    }

    public async Task<UserOutcome> CreateAsync(
        CreateUserRequest? request,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateCreate(request);
        if (errors.Count > 0)
        {
            return UserOutcome.ValidationFailed(errors);
        }

        var username = request!.Username!;
        var displayName = request.DisplayName!;
        var password = request.Password!;
        var enabled = request.Enabled ?? true;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        if (await _userRepository.UsernameExistsAsync(username, cancellationToken))
        {
            await uow.CompleteAsync(cancellationToken);
            return UserOutcome.Conflict("用户名已存在。");
        }

        var now = DateTime.UtcNow;
        var user = new IamUser(
            Guid.NewGuid(),
            username,
            displayName,
            _passwordHasher.Hash(password),
            enabled,
            tokenVersion: 0,
            createdAt: now,
            updatedAt: now);

        await _userRepository.InsertAsync(user, autoSave: false, cancellationToken);

        try
        {
            await uow.CompleteAsync(cancellationToken);
        }
        catch (Exception exception) when (IsUniqueConstraintViolation(exception))
        {
            return UserOutcome.Conflict("用户名已存在。");
        }

        return UserOutcome.Success(MapToDto(user));
    }

    public async Task<UserOutcome> UpdateAsync(
        Guid id,
        UpdateUserRequest? request,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateUpdate(request);
        if (errors.Count > 0)
        {
            return UserOutcome.ValidationFailed(errors);
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var user = await _userRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        if (user is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return UserOutcome.NotFound();
        }

        var wasEnabled = user.Enabled;
        var targetEnabled = request!.Enabled!.Value;
        var disabling = wasEnabled && !targetEnabled;
        var now = DateTime.UtcNow;

        user.DisplayName = request.DisplayName!;
        user.Enabled = targetEnabled;

        if (disabling)
        {
            user.IncrementTokenVersion();
            await InvalidateUserLoginStateAsync(user.Id, cancellationToken);
        }
        else
        {
            user.UpdatedAt = now;
        }

        await _userRepository.UpdateAsync(user, autoSave: false, cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return UserOutcome.Success(MapToDto(user));
    }

    public async Task<UserOutcome> ResetPasswordAsync(
        Guid id,
        ResetPasswordRequest? request,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateResetPassword(request);
        if (errors.Count > 0)
        {
            return UserOutcome.ValidationFailed(errors);
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var user = await _userRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        if (user is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return UserOutcome.NotFound();
        }

        user.SetPassword(_passwordHasher.Hash(request!.NewPassword!));
        user.IncrementTokenVersion();
        await InvalidateUserLoginStateAsync(user.Id, cancellationToken);

        await _userRepository.UpdateAsync(user, autoSave: false, cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return UserOutcome.Success();
    }

    public async Task<UserOutcome> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var user = await _userRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        if (user is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return UserOutcome.NotFound();
        }

        await _authorizationCodeRepository.DeleteAsync(
            code => code.UserId == id,
            autoSave: false,
            cancellationToken);
        await _sessionRepository.DeleteAsync(
            session => session.UserId == id,
            autoSave: false,
            cancellationToken);
        await _revokedTokenRepository.DeleteAsync(
            token => token.UserId == id,
            autoSave: false,
            cancellationToken);
        await _userRepository.DeleteAsync(user, autoSave: false, cancellationToken);

        await uow.CompleteAsync(cancellationToken);

        return UserOutcome.Success();
    }

    private async Task InvalidateUserLoginStateAsync(
        Guid userId,
        CancellationToken cancellationToken)
    {
        await _authorizationCodeRepository.DeleteAsync(
            code => code.UserId == userId && code.ConsumedAt == null,
            autoSave: false,
            cancellationToken);
        await _sessionRepository.DeleteAsync(
            session => session.UserId == userId,
            autoSave: false,
            cancellationToken);
    }

    private static Dictionary<string, string[]> ValidateCreate(CreateUserRequest? request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        AddFieldErrors(errors, "username", InputValidators.ValidateUsername(request?.Username));
        AddFieldErrors(
            errors,
            "displayName",
            InputValidators.ValidateDisplayName(request?.DisplayName));
        AddFieldErrors(errors, "password", InputValidators.ValidatePassword(request?.Password));
        return errors;
    }

    private static Dictionary<string, string[]> ValidateUpdate(UpdateUserRequest? request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        AddFieldErrors(
            errors,
            "displayName",
            InputValidators.ValidateDisplayName(request?.DisplayName));

        if (request?.Enabled is null)
        {
            errors["enabled"] = new[] { "enabled 不能为空。" };
        }

        return errors;
    }

    private static Dictionary<string, string[]> ValidateResetPassword(
        ResetPasswordRequest? request)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        AddFieldErrors(
            errors,
            "newPassword",
            InputValidators.ValidatePassword(request?.NewPassword));
        return errors;
    }

    private static Dictionary<string, string[]> ValidateList(
        int? page,
        int? pageSize,
        string? keyword)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (page is not null && page < 1)
        {
            errors["page"] = new[] { "page 须大于等于 1。" };
        }

        if (pageSize is not null
            && (pageSize < 1 || pageSize > InputValidators.MaxPageSize))
        {
            errors["pageSize"] = new[] { "pageSize 须在 1～100 之间。" };
        }

        AddFieldErrors(errors, "keyword", InputValidators.ValidateKeyword(keyword));
        return errors;
    }

    private static void AddFieldErrors(
        Dictionary<string, string[]> errors,
        string field,
        ValidationResult validation)
    {
        if (validation.IsValid)
        {
            return;
        }

        errors[field] = validation.Errors
            .Select(error => string.IsNullOrWhiteSpace(error.Message)
                ? "参数非法。"
                : error.Message)
            .ToArray();
    }

    private static UserDto MapToDto(IamUser user)
    {
        return new UserDto
        {
            Id = user.Id,
            Username = user.Username,
            DisplayName = user.DisplayName,
            Enabled = user.Enabled,
            CreatedAt = user.CreatedAt,
            UpdatedAt = user.UpdatedAt
        };
    }

    private static bool IsUniqueConstraintViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            var typeName = current.GetType().Name;
            if ((string.Equals(typeName, "DbUpdateException", StringComparison.Ordinal)
                    || string.Equals(typeName, "SqliteException", StringComparison.Ordinal))
                && current.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
