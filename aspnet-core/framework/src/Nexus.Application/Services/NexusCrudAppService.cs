using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.ObjectMapping;

namespace Nexus.Application.Services;

public abstract class NexusCrudAppService<TEntity, TDto, TKey, TListInput, TCreateInput, TUpdateInput>
    : NexusReadOnlyAppService<TEntity, TDto, TKey, TListInput>,
        INexusCrudAppService<TDto, TKey, TListInput, TCreateInput, TUpdateInput>
    where TEntity : class, IAggregateRoot<TKey>
    where TDto : class
    where TKey : notnull
    where TListInput : PageInput
{
    private readonly IRepository<TEntity, TKey> _repository;
    private readonly IObjectMapper _mapper;

    protected NexusCrudAppService(IRepository<TEntity, TKey> repository, IObjectMapper mapper)
        : base(repository)
    {
        _repository = repository;
        _mapper = mapper;
    }

    protected abstract Task<TEntity> CreateEntityAsync(TCreateInput input, CancellationToken cancellationToken);

    protected abstract Task UpdateEntityAsync(TEntity entity, TUpdateInput input, CancellationToken cancellationToken);

    public virtual async Task<TDto> CreateAsync(TCreateInput input, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(NexusOperation.Create, cancellationToken);
        var entity = await CreateEntityAsync(input, cancellationToken);
        var saved = await _repository.InsertAsync(entity, autoSave: EqualityComparer<TKey>.Default.Equals(entity.Id, default),
            cancellationToken: cancellationToken);
        return _mapper.Map<TEntity, TDto>(saved);
    }

    public virtual async Task<TDto> UpdateAsync(TKey id, TUpdateInput input, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(NexusOperation.Update, cancellationToken);
        var entity = await LoadAsync(id, cancellationToken);
        await UpdateEntityAsync(entity, input, cancellationToken);
        var saved = await _repository.UpdateAsync(entity, cancellationToken: cancellationToken);
        return _mapper.Map<TEntity, TDto>(saved);
    }

    public virtual async Task DeleteAsync(TKey id, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(NexusOperation.Delete, cancellationToken);
        var entity = await LoadAsync(id, cancellationToken);
        await _repository.DeleteAsync(entity, cancellationToken: cancellationToken);
    }

    private async Task<TEntity> LoadAsync(TKey id, CancellationToken cancellationToken)
    {
        return await _repository.AsyncExecuter.SingleOrDefaultAsync(await ByIdAsync(id), cancellationToken)
            ?? throw new EntityNotFoundException(typeof(TEntity), id);
    }
}
