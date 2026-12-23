using Nexus.Iam.Pagination;
using Volo.Abp;
using Volo.Abp.Application.Services;
using static Nexus.Iam.Errors.IamErrorCodes;

namespace Nexus.Iam.Sessions;

public class SessionAppService : ApplicationService, ISessionAppService
{
    private readonly ISessionLifecycleAppService sessions;

    public SessionAppService(ISessionLifecycleAppService sessions)
    {
        this.sessions = sessions;
    }

    public virtual async Task<PageResult<DeviceSummary>> GetListAsync(int? page, CancellationToken ct)
    {
        if (page is < 1 or > int.MaxValue / IamLimits.HistoryPageSize)
            throw new BusinessException(InvalidRequest);
        return await sessions.OnlineAsync(null, null, page ?? 1, ct);
    }
}
