using Nexus.Application.Contracts.Pagination;

namespace Nexus.Application.Contracts.Services;

public interface INexusCrudAppService<TDto, TKey, TListInput, TCreateInput, TUpdateInput>
    : INexusReadOnlyAppService<TDto, TKey, TListInput>
    where TListInput : PageInput
{
    Task<TDto> CreateAsync(TCreateInput input, CancellationToken cancellationToken = default);

    Task<TDto> UpdateAsync(TKey id, TUpdateInput input, CancellationToken cancellationToken = default);

    Task DeleteAsync(TKey id, CancellationToken cancellationToken = default);
}
