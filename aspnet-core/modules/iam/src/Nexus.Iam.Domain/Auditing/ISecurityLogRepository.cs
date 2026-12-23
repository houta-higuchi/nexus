using Volo.Abp.Identity;

namespace Nexus.Iam.Auditing;

public interface ISecurityLogRepository
{
    Task PurgeAsync(DateTime cutoff, CancellationToken ct);
    Task<List<IdentitySecurityLog>> RecentAsync(Guid owner, string[] actions, CancellationToken ct);
    Task<List<IdentitySecurityLog>> ListAsync(string? requestId, int page, CancellationToken ct);
}
