using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Files;

public interface IRecycleAppService : IApplicationService
{
    Task<PageResultDto<RecycledFileDto>> GetListAsync(PageInput input, CancellationToken ct);
    Task DeleteAsync(Guid fileId, CancellationToken ct);
    Task RestoreAsync(Guid fileId, CancellationToken ct);
    Task PurgeAsync(Guid fileId, CancellationToken ct);
}
