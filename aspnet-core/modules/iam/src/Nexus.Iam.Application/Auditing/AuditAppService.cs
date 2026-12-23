using Nexus.Iam.Pagination;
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

    public virtual async Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page, CancellationToken ct)
    {
        if (requestId?.Length > 64)
            throw new BusinessException(InvalidRequest);
        return await history.ListAsync(requestId, PageLimits.History(page), ct);
    }
}
