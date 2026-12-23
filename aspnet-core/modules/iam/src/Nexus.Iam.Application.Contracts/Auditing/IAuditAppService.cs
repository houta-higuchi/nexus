using Volo.Abp.Application.Services;

namespace Nexus.Iam.Auditing;

public interface IAuditAppService : IApplicationService
{
    Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page, CancellationToken ct = default);
}
