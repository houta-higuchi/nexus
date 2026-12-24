using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Archives;

public interface IArchiveRuleAppService : IApplicationService
{
    Task<PageResultDto<ArchiveExceptionDto>> GetExceptionsAsync(PageInput input, CancellationToken ct);
    Task<PageResultDto<ArchiveRuleDto>> GetListAsync(PageInput input, CancellationToken ct);
    Task DeleteAsync(Guid id, long revision, CancellationToken ct);
    Task<ArchiveRuleDto> CreateAsync(ArchiveRuleInput input, CancellationToken ct);
    Task<ArchiveRuleDto> UpdateAsync(Guid id, ArchiveRuleInput input, CancellationToken ct);
}
