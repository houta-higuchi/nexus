using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Directories;
using Volo.Abp;

namespace Nexus.File.HttpApi.Directories;

[Route("api/file/directories")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class DirectoryController : ControllerBase, IDirectoryAppService
{
    private readonly IDirectoryAppService _directories;

    public DirectoryController(IDirectoryAppService directories)
    {
        _directories = directories;
    }

    [HttpPost]
    public Task<DirectoryDto> CreateAsync([FromBody] CreateDirectoryInput input, CancellationToken ct) =>
        _directories.CreateAsync(input, ct);

    [HttpPut("{id:guid}")]
    public Task<DirectoryDto> UpdateAsync(Guid id, [FromBody] UpdateDirectoryInput input, CancellationToken ct) =>
        _directories.UpdateAsync(id, input, ct);

    [HttpGet]
    public Task<PageResultDto<DirectoryDto>> GetListAsync([FromQuery] DirectoryListInput input, CancellationToken ct) =>
        _directories.GetListAsync(input, ct);

    [HttpGet("{id:guid}/path")]
    public Task<DirectoryDto[]> GetPathAsync(Guid id, CancellationToken ct) => _directories.GetPathAsync(id, ct);

    [HttpDelete("{id:guid}")]
    public Task<DirectoryDeletionDto> DeleteAsync(Guid id, [FromQuery] bool confirm, CancellationToken ct) =>
        _directories.DeleteAsync(id, confirm, ct);
}
