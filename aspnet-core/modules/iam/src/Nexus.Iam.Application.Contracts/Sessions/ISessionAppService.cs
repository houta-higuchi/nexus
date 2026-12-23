using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.Iam.Sessions;

public interface ISessionAppService : IApplicationService
{
    Task<PageResult<DeviceSummary>> GetListAsync(int? page, CancellationToken ct = default);
}
