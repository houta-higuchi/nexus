using Microsoft.AspNetCore.Mvc;
using Nexus.File.FileReads;
using Volo.Abp;

namespace Nexus.File.HttpApi.FileReads;

[Route("internal/file/version-retirements")]
[TypeFilter<FileSessionFilter>]
[TypeFilter<IndexReadFilter>]
[ApiController]
[RemoteService]
public class RetirementController : ControllerBase, IRetirementAppService
{
    private readonly IRetirementAppService service;

    public RetirementController(IRetirementAppService service)
    {
        this.service = service;
    }

    [HttpPost("check")]
    [RequestSizeLimit(1024)]
    public Task<RetirementDto> RetirementAsync([FromBody] RetirementInput input, CancellationToken ct) =>
        service.RetirementAsync(input, ct);
}
