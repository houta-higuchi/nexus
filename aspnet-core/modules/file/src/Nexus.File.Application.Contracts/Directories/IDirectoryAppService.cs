using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Directories;

public interface IDirectoryAppService : IApplicationService
{
    Task<DirectoryDto> CreateAsync(CreateDirectoryInput input, CancellationToken ct);
    Task<DirectoryDto> UpdateAsync(Guid id, UpdateDirectoryInput input, CancellationToken ct);
    Task<PageResultDto<DirectoryDto>> GetListAsync(DirectoryListInput input, CancellationToken ct);
    Task<DirectoryDto[]> GetPathAsync(Guid id, CancellationToken ct);
    Task<DirectoryDeletionDto> DeleteAsync(Guid id, bool confirm, CancellationToken ct);
}
