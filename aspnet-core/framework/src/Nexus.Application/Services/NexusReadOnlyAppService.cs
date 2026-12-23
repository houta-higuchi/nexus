using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Services;
using Nexus.Application.Queries;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Application.Services;

public abstract class NexusReadOnlyAppService<TEntity, TDto, TKey, TListInput>
    : ApplicationService, INexusReadOnlyAppService<TDto, TKey, TListInput>
    where TEntity : class, IEntity<TKey>
    where TDto : class
    where TKey : notnull
    where TListInput : PageInput
{
    private readonly IReadOnlyRepository<TEntity, TKey> _repository;

    protected NexusReadOnlyAppService(IReadOnlyRepository<TEntity, TKey> repository)
    {
        _repository = repository;
    }

    protected abstract Task AuthorizeAsync(NexusOperation operation, CancellationToken cancellationToken);

    protected abstract Expression<Func<TEntity, TDto>> Projection();

    protected virtual IQueryable<TEntity> Scope(IQueryable<TEntity> query) => query;

    protected virtual IQueryable<TEntity> Filter(IQueryable<TEntity> query, TListInput input) => query;

    protected virtual IOrderedQueryable<TEntity> Sort(IQueryable<TEntity> query, string? sorting)
    {
        if (sorting != null) throw new ValidationException(PageInput.UnsupportedSorting(), null, sorting);
        return query.OrderBy(entity => entity.Id);
    }

    public virtual async Task<TDto> GetAsync(TKey id, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(NexusOperation.Get, cancellationToken);
        var query = (await ByIdAsync(id)).Select(Projection());
        return await _repository.AsyncExecuter.SingleOrDefaultAsync(query, cancellationToken)
            ?? throw new EntityNotFoundException(typeof(TEntity), id);
    }

    public virtual async Task<PageResultDto<TDto>> GetListAsync(
        TListInput input, CancellationToken cancellationToken = default)
    {
        await AuthorizeAsync(NexusOperation.GetList, cancellationToken);
        var query = Filter(Scope(await _repository.GetQueryableAsync()), input);
        return await query.ToPageAsync(input, Sort, entity => entity.Id, Projection(),
            _repository.AsyncExecuter, cancellationToken);
    }

    protected async Task<IQueryable<TEntity>> ByIdAsync(TKey id)
    {
        var query = Scope(await _repository.GetQueryableAsync());
        return query.Where(entity => entity.Id.Equals(id));
    }
}
