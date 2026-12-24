using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Tasks;
using Volo.Abp;

namespace Nexus.File.HttpApi.Tasks;

[Route("api/file/tasks")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class FileTaskController : ControllerBase, IFileTaskAppService
{
    private readonly IFileTaskAppService _tasks;

    public FileTaskController(IFileTaskAppService tasks)
    {
        _tasks = tasks;
    }

    [HttpGet]
    public Task<PageResultDto<FileTaskDto>> GetListAsync([FromQuery] TaskListInput input, CancellationToken ct) =>
        _tasks.GetListAsync(input, ct);

    [HttpGet("{id:guid}")]
    public Task<FileTaskDto> GetAsync(Guid id, CancellationToken ct) => _tasks.GetAsync(id, ct);

    [HttpPost("{id:guid}/{operation}")]
    public async Task ControlAsync(Guid id, string operation, CancellationToken ct)
    {
        await _tasks.ControlAsync(id, operation, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("batch")]
    public async Task<TaskReceiptDto> BatchAsync([FromBody] BatchFilesInput input, CancellationToken ct)
    {
        var receipt = await _tasks.BatchAsync(input, ct);
        Response.StatusCode = 202;
        return receipt;
    }

    [HttpGet("{id:guid}/failures")]
    public Task<PageResultDto<TaskFailureDto>> GetFailuresAsync(Guid id, [FromQuery] PageInput input, CancellationToken ct) =>
        _tasks.GetFailuresAsync(id, input, ct);
}
