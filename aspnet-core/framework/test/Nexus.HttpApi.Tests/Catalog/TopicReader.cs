using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.HttpApi.Tests.Catalog;

public abstract class TopicReader : ApplicationService
{
    protected TopicReader()
    {
    }

    public virtual Task<TopicDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TopicDto(id));

    public virtual Task<PageResultDto<TopicDto>> GetListAsync(PageInput input,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PageResultDto<TopicDto>(100, [new TopicDto(input.GetOffset() + 1)]));

    public virtual Task DeleteAsync(int id) => Task.CompletedTask;
}
