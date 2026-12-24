using Nexus.Application.Contracts.Pagination;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Data;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Application.Services;

namespace Nexus.HttpApi.Tests.Catalog;

[RemoteService(true)]
public class NoteAppService : ApplicationService, INoteAppService
{
    private readonly ITopicAppService topics;

    public NoteAppService(ITopicAppService topics)
    {
        this.topics = topics;
    }

    public virtual Task<TopicDto> GetAsync(int id, CancellationToken cancellationToken = default) =>
        id switch
        {
            1 => throw new EntityNotFoundException(),
            2 => throw new BusinessException("Nexus.Catalog:Duplicate", "private-business"),
            3 => throw new AbpDbConcurrencyException(),
            4 => throw new InvalidOperationException("private-secret"),
            5 => throw new HttpRequestException("private-address"),
            6 => throw new AbpAuthorizationException(),
            7 => throw new System.ComponentModel.DataAnnotations.ValidationException("private-validation"),
            8 => WaitForDependencyAsync(cancellationToken),
            _ => Task.FromResult(new TopicDto(id))
        };

    private static async Task<TopicDto> WaitForDependencyAsync(CancellationToken cancellationToken)
    {
        using var client = new HttpClient(new SlowDependency()) { Timeout = TimeSpan.FromMilliseconds(100) };
        using var response = await client.GetAsync("https://private-host.invalid/", cancellationToken);
        return new TopicDto(8);
    }

    private sealed class SlowDependency : HttpMessageHandler
    {
        public SlowDependency()
        {
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            await Task.Delay(Timeout.Infinite, ct);
            return new HttpResponseMessage();
        }
    }

    public virtual Task<PageResultDto<TopicDto>> GetListAsync(PageInput input,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PageResultDto<TopicDto>(0, []));

    public virtual Task<TopicDto> CreateAsync(CreateNoteInput input, CancellationToken cancellationToken = default) =>
        topics.GetAsync(input.Quantity, cancellationToken);

    public virtual Task<TopicDto> UpdateAsync(int id, UpdateNoteInput input, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TopicDto(id + input.Adjustment));

    public virtual Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
        id == 6 ? throw new AbpAuthorizationException() : Task.CompletedTask;
}
