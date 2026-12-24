using Nexus.File.Tasks;
using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Tags;
using Volo.Abp;

namespace Nexus.File.HttpApi.Tags;

[Route("api/file/tags")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class TagController : ControllerBase, ITagAppService
{
    private readonly ITagAppService _tags;

    public TagController(ITagAppService tags)
    {
        _tags = tags;
    }

    [HttpGet]
    public Task<PageResultDto<TagDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        _tags.GetListAsync(input, ct);

    [HttpPost]
    public Task<TagDto> CreateAsync([FromBody] CreateTagInput input, CancellationToken ct) =>
        _tags.CreateAsync(input, ct);

    [HttpPatch("{id:guid}")]
    public Task<TagDto> UpdateAsync(Guid id, [FromBody] UpdateTagInput input, CancellationToken ct) =>
        _tags.UpdateAsync(id, input, ct);

    [HttpDelete("{id:guid}")]
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await _tags.DeleteAsync(id, ct);
        Response.StatusCode = 204;
    }

    [HttpGet("{id:guid}/values")]
    public Task<PageResultDto<TagValueDto>> GetValuesAsync(Guid id, [FromQuery] PageInput input, CancellationToken ct) =>
        _tags.GetValuesAsync(id, input, ct);

    [HttpPost("{id:guid}/values")]
    public Task<TagValueDto> CreateValueAsync(Guid id, [FromBody] CreateTagValueInput input, CancellationToken ct) =>
        _tags.CreateValueAsync(id, input, ct);

    [HttpPatch("{id:guid}/values/{valueId:guid}")]
    public Task<TagValueDto> UpdateValueAsync(Guid id, Guid valueId, [FromBody] UpdateTagValueInput input, CancellationToken ct) =>
        _tags.UpdateValueAsync(id, valueId, input, ct);

    [HttpDelete("{id:guid}/values/{valueId:guid}")]
    public async Task DeleteValueAsync(Guid id, Guid valueId, CancellationToken ct)
    {
        await _tags.DeleteValueAsync(id, valueId, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("{id:guid}/merge/{targetId:guid}")]
    public async Task<TaskReceiptDto> MergeAsync(Guid id, Guid targetId, CancellationToken ct)
    {
        var receipt = await _tags.MergeAsync(id, targetId, ct);
        Response.StatusCode = 202;
        return receipt;
    }
}
