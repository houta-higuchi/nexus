using Volo.Abp.Application.Services;

namespace Nexus.Iam;

public interface ISessionAppService : IApplicationService
{
    Task<PageResult<DeviceSummary>> GetListAsync(int? page, CancellationToken ct = default);
}
