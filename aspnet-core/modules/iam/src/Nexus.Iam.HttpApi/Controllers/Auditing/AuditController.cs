using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Auditing;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Auditing;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Authenticated exclusively by Bearer. The browser-facing BFF checks CSRF.
public class AuditController : AbpControllerBase, IAuditAppService
{
    private readonly IAuditAppService service;

    public AuditController(IAuditAppService service)
    {
        this.service = service;
    }

    [HttpGet("audit")]
    public Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page,
        string? decisionId, string? chainRequestId, CancellationToken ct) =>
        service.GetListAsync(requestId, page, decisionId, chainRequestId, ct);
}
