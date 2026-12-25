using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Archives;
using Volo.Abp;

namespace Nexus.File.HttpApi.Archives;

[Route("api/file/archive-rules")]
[TypeFilter<FileSessionFilter>]
[RemoteService]
[ApiController]
public class ArchiveRuleController : ControllerBase, IArchiveRuleAppService
{
    private readonly IArchiveRuleAppService _rules;

    public ArchiveRuleController(IArchiveRuleAppService rules)
    {
        _rules = rules;
    }

    [HttpGet("exceptions")]
    public Task<PageResultDto<ArchiveExceptionDto>> GetExceptionsAsync([FromQuery] PageInput input, CancellationToken ct) =>
        _rules.GetExceptionsAsync(input, ct);

    [HttpGet]
    public Task<PageResultDto<ArchiveRuleDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        _rules.GetListAsync(input, ct);

    [HttpDelete("{id:guid}")]
    public async Task DeleteAsync(Guid id, [FromQuery] long revision, CancellationToken ct)
    {
        await _rules.DeleteAsync(id, revision, ct);
        Response.StatusCode = 204;
    }

    [HttpPost]
    public Task<ArchiveRuleDto> CreateAsync([FromBody] CreateArchiveRuleInput input, CancellationToken ct) =>
        _rules.CreateAsync(input, ct);

    [HttpPut("{id:guid}")]
    public Task<ArchiveRuleDto> UpdateAsync(Guid id, [FromBody] UpdateArchiveRuleInput input, CancellationToken ct) =>
        _rules.UpdateAsync(id, input, ct);
}
