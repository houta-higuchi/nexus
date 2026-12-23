using System.Linq.Expressions;
using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Linq;

namespace Nexus.Application.Queries;

public static class NexusQueryableExtensions
{
    public static async Task<PageResultDto<TDto>> ToPageAsync<TEntity, TKey, TDto>(
        this IQueryable<TEntity> filtered,
        PageInput input,
        Func<IQueryable<TEntity>, string?, IOrderedQueryable<TEntity>> sort,
        Expression<Func<TEntity, TKey>> uniqueKey,
        Expression<Func<TEntity, TDto>> projection,
        IAsyncQueryableExecuter executer,
        CancellationToken cancellationToken = default)
    {
        var offset = input.GetOffset();
        var total = await executer.LongCountAsync(filtered, cancellationToken);
        if (offset >= total)
            return new PageResultDto<TDto>(total, []);

        var page = sort(filtered, input.Sorting).ThenBy(uniqueKey)
            .PageBy(offset, input.PageSize).Select(projection);
        return new PageResultDto<TDto>(total, await executer.ToListAsync(page, cancellationToken));
    }
}
