using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Auditing;

[RemoteService(false)]
public interface ISecurityHistoryAppService : IApplicationService
{
    Task PurgeAsync(DateTime utcNow, CancellationToken ct);
    Task<List<RecentLogin>> RecentAsync(Guid owner, CancellationToken ct);
    Task<List<AuditRow>> ListAsync(string? requestId, int page, CancellationToken ct);
}
