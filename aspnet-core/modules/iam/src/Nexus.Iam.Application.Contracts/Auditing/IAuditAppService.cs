using Volo.Abp.Application.Services;

namespace Nexus.Iam;

public interface IAuditAppService : IApplicationService
{
    Task<List<AuditRow>> GetListAsync(string? requestId, int? page, CancellationToken ct = default);
}
