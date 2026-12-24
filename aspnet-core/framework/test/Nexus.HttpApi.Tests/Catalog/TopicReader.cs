using System.Diagnostics;
using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.HttpApi.Tests.Catalog;

public abstract class TopicReader : ApplicationService
{
    private static readonly ActivitySource Source = new ActivitySource("Nexus.Catalog");

    protected TopicReader()
    {
    }

    public virtual async Task<TopicDto> GetAsync(int id, CancellationToken cancellationToken = default)
    {
        using var step = Source.StartActivity("catalog.read");
        await Task.Delay(15, cancellationToken);
        if (id == 4) throw new InvalidOperationException("private-topic");
        step?.SetStatus(ActivityStatusCode.Ok);
        return new TopicDto(id);
    }

    public virtual Task<PageResultDto<TopicDto>> GetListAsync(PageInput input,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PageResultDto<TopicDto>(100, [new TopicDto(input.GetOffset() + 1)]));

    public virtual Task DeleteAsync(int id) => Task.CompletedTask;
}
