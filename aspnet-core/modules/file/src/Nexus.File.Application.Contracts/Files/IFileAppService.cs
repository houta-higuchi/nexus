using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Files;

public interface IFileAppService : IApplicationService
{
    Task<PageResultDto<FileItemDto>> GetListAsync(FileListInput input, CancellationToken ct);
    Task<PageResultDto<SourceDto>> GetSourcesAsync(Guid fileId, PageInput input, CancellationToken ct);
    Task AddAsync(Guid fileId, Guid directoryId, CancellationToken ct);
    Task RemoveAsync(Guid fileId, Guid directoryId, CancellationToken ct);
    Task MoveAsync(Guid fileId, Guid directoryId, FileDestinationInput input, CancellationToken ct);
    Task<FileDetailDto> CopyAsync(Guid fileId, FileDestinationInput input, CancellationToken ct);
    Task<FileDetailDto> GetAsync(Guid fileId, CancellationToken ct);
}
