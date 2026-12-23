using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Pagination;
using Nexus.Iam.Permissions;
using Nexus.Iam.Sessions;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Sessions;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Authenticated exclusively by Bearer. The browser-facing BFF checks CSRF.
public class SessionController : AbpControllerBase, ISessionAppService
{
    private readonly ISessionAppService service;

    public SessionController(ISessionAppService service)
    {
        this.service = service;
    }

    [HttpGet("sessions")]
    [IamPermission(IamPermissions.Sessions, DeniedAction = "SessionQueryDenied")]
    public Task<PageResultDto<DeviceSummaryDto>> GetListAsync(int? page, CancellationToken ct) =>
        service.GetListAsync(page, ct);
}
