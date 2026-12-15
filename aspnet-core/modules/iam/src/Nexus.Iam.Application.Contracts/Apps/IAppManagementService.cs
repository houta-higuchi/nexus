namespace Nexus.Iam.Apps;

/// <summary>
/// Application registry operations exposed under /api/apps. The registry is an
/// independent platform application ledger and has no effect on login or
/// authorization behavior.
/// </summary>
public interface IAppManagementService
{
    Task<AppListOutcome> GetListAsync(
        int? page,
        int? pageSize,
        string? keyword,
        CancellationToken cancellationToken = default);

    Task<AppOutcome> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default);

    Task<AppOutcome> CreateAsync(
        CreateAppRequest? request,
        CancellationToken cancellationToken = default);

    Task<AppOutcome> UpdateAsync(
        Guid id,
        UpdateAppRequest? request,
        CancellationToken cancellationToken = default);

    Task<AppOutcome> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default);
}
