using Nexus.File.Tasks;
using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Tags;

public interface ITagAppService : IApplicationService
{
    Task<PageResultDto<TagDto>> GetListAsync(PageInput input, CancellationToken ct);
    Task<TagDto> CreateAsync(CreateTagInput input, CancellationToken ct);
    Task<TagDto> UpdateAsync(Guid id, UpdateTagInput input, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task<PageResultDto<TagValueDto>> GetValuesAsync(Guid id, PageInput input, CancellationToken ct);
    Task<TagValueDto> CreateValueAsync(Guid id, CreateTagValueInput input, CancellationToken ct);
    Task<TagValueDto> UpdateValueAsync(Guid id, Guid valueId, UpdateTagValueInput input, CancellationToken ct);
    Task DeleteValueAsync(Guid id, Guid valueId, CancellationToken ct);
    Task<TaskReceiptDto> MergeAsync(Guid id, Guid targetId, CancellationToken ct);
}
