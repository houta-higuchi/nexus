using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Auditing;
using Nexus.Iam.Permissions;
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
    [IamPermission(IamPermissions.Audit)]
    public Task<List<AuditRowDto>> GetListAsync(string? requestId, int? page, CancellationToken ct) =>
        service.GetListAsync(requestId, page, ct);
}
