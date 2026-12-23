using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Sessions;

public class SessionAppService : ApplicationService, ISessionAppService
{
    private readonly ISessionLifecycleAppService sessions;

    public SessionAppService(ISessionLifecycleAppService sessions)
    {
        this.sessions = sessions;
    }

    public virtual async Task<PageResultDto<DeviceSummaryDto>> GetListAsync(int? page, CancellationToken ct)
    {
        return await sessions.OnlineAsync(null, null, PageLimits.History(page), ct);
    }
}
