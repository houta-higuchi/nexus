using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Files;
using Volo.Abp;

namespace Nexus.File.HttpApi.Files;

[Route("api/file/files")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class FileController : ControllerBase, IFileAppService
{
    private readonly IFileAppService _files;

    public FileController(IFileAppService files)
    {
        _files = files;
    }

    [HttpGet]
    public Task<PageResultDto<FileItemDto>> GetListAsync([FromQuery] FileListInput input, CancellationToken ct) =>
        _files.GetListAsync(input, ct);

    [HttpGet("{fileId:guid}/versions")]
    public Task<PageResultDto<FileVersionItemDto>> GetVersionsAsync(Guid fileId, [FromQuery] PageInput input, CancellationToken ct) =>
        _files.GetVersionsAsync(fileId, input, ct);

    [HttpGet("{fileId:guid}/sources")]
    public Task<PageResultDto<SourceDto>> GetSourcesAsync(Guid fileId, [FromQuery] PageInput input, CancellationToken ct) =>
        _files.GetSourcesAsync(fileId, input, ct);

    [HttpPut("{fileId:guid}/directories/{directoryId:guid}")]
    public async Task AddAsync(Guid fileId, Guid directoryId, CancellationToken ct)
    {
        await _files.AddAsync(fileId, directoryId, ct);
        Response.StatusCode = 204;
    }

    [HttpDelete("{fileId:guid}/directories/{directoryId:guid}")]
    public async Task RemoveAsync(Guid fileId, Guid directoryId, CancellationToken ct)
    {
        await _files.RemoveAsync(fileId, directoryId, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("{fileId:guid}/directories/{directoryId:guid}/move")]
    public async Task MoveAsync(Guid fileId, Guid directoryId, [FromBody] FileDestinationInput input, CancellationToken ct)
    {
        await _files.MoveAsync(fileId, directoryId, input, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("{fileId:guid}/copy")]
    public Task<FileDetailDto> CopyAsync(Guid fileId, [FromBody] CopyFileInput input, CancellationToken ct) =>
        _files.CopyAsync(fileId, input, ct);

    [HttpGet("operations")]
    public Task<PageResultDto<FileOperationDto>> GetOperationsAsync([FromQuery] OperationListInput input, CancellationToken ct) =>
        _files.GetOperationsAsync(input, ct);

    [HttpGet("{fileId:guid}/history")]
    public Task<PageResultDto<FileOperationDto>> GetHistoryAsync(Guid fileId, [FromQuery] PageInput input, CancellationToken ct) =>
        _files.GetHistoryAsync(fileId, input, ct);

    [HttpPatch("{fileId:guid}")]
    public Task<FileDetailDto> RenameAsync(Guid fileId, [FromBody] RenameFileInput input, CancellationToken ct) =>
        _files.RenameAsync(fileId, input, ct);

    [HttpGet("{fileId:guid}")]
    public Task<FileDetailDto> GetAsync(Guid fileId, CancellationToken ct) => _files.GetAsync(fileId, ct);

    [HttpPut("{fileId:guid}/tags")]
    public Task<FileDetailDto> ReplaceTagsAsync(Guid fileId, [FromBody] ReplaceFileTagsInput input, CancellationToken ct) =>
        _files.ReplaceTagsAsync(fileId, input, ct);
}
