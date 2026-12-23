using Volo.Abp;
using Volo.Abp.Application.Services;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Auditing;

public class AuditAppService : ApplicationService, IAuditAppService
{
    private readonly ISecurityHistoryAppService history;

    public AuditAppService(ISecurityHistoryAppService history)
    {
        this.history = history;
    }

    public virtual async Task<List<AuditRow>> GetListAsync(string? requestId, int? page, CancellationToken ct)
    {
        if (requestId?.Length > 64 || page is < 1 or > int.MaxValue / IamLimits.HistoryPageSize)
            throw new BusinessException(InvalidRequest);
        return await history.ListAsync(requestId, page ?? 1, ct);
    }
}
