namespace Nexus.Iam.Authorization;

public interface IFileQaCallRepository
{
    Task<bool> IssueAsync(Guid id, Guid chain, DateTimeOffset expiresAt, DateTimeOffset now, CancellationToken ct);
    Task<bool> ConsumeAsync(Guid id, Guid chain, DateTimeOffset now, CancellationToken ct);
    Task<bool> ExclusiveRoleAsync(Guid roleId, Guid machine, CancellationToken ct);
}
