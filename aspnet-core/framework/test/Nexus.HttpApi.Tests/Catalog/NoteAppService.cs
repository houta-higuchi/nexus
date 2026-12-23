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
    public NoteAppService()
    {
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
            _ => Task.FromResult(new TopicDto(id))
        };

    public virtual Task<PageResultDto<TopicDto>> GetListAsync(PageInput input,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new PageResultDto<TopicDto>(0, []));

    public virtual Task<TopicDto> CreateAsync(NoteInput input, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TopicDto(input.Quantity));

    public virtual Task<TopicDto> UpdateAsync(int id, NoteInput input, CancellationToken cancellationToken = default) =>
        Task.FromResult(new TopicDto(id + input.Quantity));

    public virtual Task DeleteAsync(int id, CancellationToken cancellationToken = default) =>
        id == 6 ? throw new AbpAuthorizationException() : Task.CompletedTask;
}
