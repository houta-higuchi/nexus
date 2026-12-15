namespace Nexus.Iam.Users;

/// <summary>
/// User management operations exposed under /api/users. Lifecycle operations
/// invalidate active sessions, unused authorization codes and previously issued
/// access tokens via TokenVersion.
/// </summary>
public interface IUserManagementService
{
    Task<UserListOutcome> GetListAsync(
        int? page,
        int? pageSize,
        string? keyword,
        CancellationToken cancellationToken = default);

    Task<UserOutcome> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<UserOutcome> CreateAsync(
        CreateUserRequest? request,
        CancellationToken cancellationToken = default);

    Task<UserOutcome> UpdateAsync(
        Guid id,
        UpdateUserRequest? request,
        CancellationToken cancellationToken = default);

    Task<UserOutcome> ResetPasswordAsync(
        Guid id,
        ResetPasswordRequest? request,
        CancellationToken cancellationToken = default);

    Task<UserOutcome> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
