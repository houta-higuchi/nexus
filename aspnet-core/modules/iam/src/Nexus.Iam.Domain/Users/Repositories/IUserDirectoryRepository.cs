namespace Nexus.Iam.Users;

public interface IUserDirectoryRepository
{
    Task<Guid?> PrimaryOrganizationAsync(Guid id, CancellationToken ct);
    Task LockAdministratorsAsync(CancellationToken ct);
    Task<(bool IsAdministrator, bool HasOtherActiveAdministrator)> AdministratorsAsync(Guid userId, DateTimeOffset now, CancellationToken ct);
    Task<List<string[]>> AdministratorFeaturesAsync(DateTimeOffset now, int offset, int size, CancellationToken ct);
    Task LockLoginAsync(string? normalizedName, CancellationToken ct);
    Task<bool> HasDuplicateAsync(Guid? id, string? normalizedName, string? normalizedEmail, string? phone, CancellationToken ct);
    Task<(int Total, List<UserDirectoryEntry> Rows)> ListAsync(string? userName, int page, int pageSize, CancellationToken ct, Guid[]? allowed = null,
        Guid? id = null, System.Linq.Expressions.Expression<Func<Guid, Guid, bool>>? range = null);
}
