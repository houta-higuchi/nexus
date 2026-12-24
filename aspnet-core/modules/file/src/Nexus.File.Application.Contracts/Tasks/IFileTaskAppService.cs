using Nexus.Application.Contracts.Pagination;
using Volo.Abp.Application.Services;

namespace Nexus.File.Tasks;

public interface IFileTaskAppService : IApplicationService
{
    Task<PageResultDto<FileTaskDto>> GetListAsync(TaskListInput input, CancellationToken ct);
    Task<FileTaskDto> GetAsync(Guid id, CancellationToken ct);
    Task ControlAsync(Guid id, string operation, CancellationToken ct);
    Task<TaskReceiptDto> BatchAsync(BatchFilesInput input, CancellationToken ct);
    Task<PageResultDto<TaskFailureDto>> GetFailuresAsync(Guid id, PageInput input, CancellationToken ct);
}
