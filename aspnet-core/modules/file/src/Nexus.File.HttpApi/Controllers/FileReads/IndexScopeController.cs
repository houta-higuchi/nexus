using Microsoft.AspNetCore.Mvc;
using Nexus.File.FileReads;
using Volo.Abp;

namespace Nexus.File.HttpApi.FileReads;

[Route("internal/file/index-scopes/{scopeId:guid}")]
[TypeFilter<FileSessionFilter>]
[TypeFilter<IndexReadFilter>]
[ApiController]
[RemoteService]
public class IndexScopeController : ControllerBase, IIndexScopeAppService
{
    private readonly IIndexScopeAppService service;

    public IndexScopeController(IIndexScopeAppService service)
    {
        this.service = service;
    }

    [HttpGet("revision")]
    public Task<SourceRevisionDto> RevisionAsync(Guid scopeId, CancellationToken ct) =>
        service.RevisionAsync(scopeId, ct);

    [HttpPost("members")]
    [RequestSizeLimit(8192)]
    public Task<SourcePageDto> MembersAsync(Guid scopeId, [FromBody] SourcePageInput input, CancellationToken ct) =>
        service.MembersAsync(scopeId, input, ct);
}
