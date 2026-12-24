using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Files;
using Volo.Abp;

namespace Nexus.File.HttpApi.Files;

[Route("api/file")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class RecycleController : ControllerBase, IRecycleAppService
{
    private readonly IRecycleAppService _bin;

    public RecycleController(IRecycleAppService bin)
    {
        _bin = bin;
    }

    [HttpGet("recycle-bin")]
    public Task<PageResultDto<RecycledFileDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        _bin.GetListAsync(input, ct);

    [HttpDelete("files/{fileId:guid}")]
    public async Task DeleteAsync(Guid fileId, CancellationToken ct)
    {
        await _bin.DeleteAsync(fileId, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("recycle-bin/{fileId:guid}/restore")]
    public async Task RestoreAsync(Guid fileId, CancellationToken ct)
    {
        await _bin.RestoreAsync(fileId, ct);
        Response.StatusCode = 204;
    }

    [HttpDelete("recycle-bin/{fileId:guid}")]
    public async Task PurgeAsync(Guid fileId, CancellationToken ct)
    {
        await _bin.PurgeAsync(fileId, ct);
        Response.StatusCode = 204;
    }
}
