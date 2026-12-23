using Nexus.Application.Contracts.Pagination;

namespace Nexus.Application.Contracts.Services;

public interface INexusReadOnlyAppService<TDto, TKey, TListInput>
    where TListInput : PageInput
{
    Task<TDto> GetAsync(TKey id, CancellationToken cancellationToken = default);

    Task<PageResultDto<TDto>> GetListAsync(TListInput input, CancellationToken cancellationToken = default);
}
