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

    public virtual async Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page,
        string? decisionId, string? chainRequestId, CancellationToken ct)
    {
        if (requestId?.Length > 64 || chainRequestId?.Length > 64 ||
            decisionId != null && !Guid.TryParseExact(decisionId, "N", out _) ||
            decisionId != null && chainRequestId != null ||
            requestId != null && (decisionId != null || chainRequestId != null))
            throw new BusinessException(InvalidRequest);
        return await history.ListAsync(requestId, PageLimits.History(page), ct, decisionId?.ToLowerInvariant(), chainRequestId);
    }
}
