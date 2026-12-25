using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Storage;

public interface IStorageAppService : IApplicationService
{
    Task<PageResultDto<StorageDto>> GetListAsync(PageInput input, CancellationToken ct);
    Task<StorageDto> CreateAsync(CreateStorageInput input, CancellationToken ct);
    Task SetDefaultAsync(Guid id, CancellationToken ct);
    Task ChangeStatusAsync(Guid id, StorageStatusInput input, CancellationToken ct);
    Task UpdateAsync(Guid id, UpdateStorageInput input, CancellationToken ct);
    Task DeleteAsync(Guid id, CancellationToken ct);
    Task TestConnectionAsync(Guid id, CancellationToken ct);
}
