using Nexus.Application.Contracts.Pagination;
using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Roles;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Bearer only. The browser-facing BFF checks CSRF.
public class ScopedRoleController : AbpControllerBase, IScopedRoleAppService
{
    private const string Assignments = "organizations/members/{userId:guid}/roles";
    private readonly IScopedRoleAppService service;

    public ScopedRoleController(IScopedRoleAppService service)
    {
        this.service = service;
    }

    [HttpGet(Assignments)]
    public Task<PageResultDto<ScopedRoleDto>> GetAssignmentsAsync(Guid userId, [FromQuery] PageInput input, CancellationToken ct) =>
        service.GetAssignmentsAsync(userId, input, ct);

    [HttpGet(Assignments + "/history")]
    public Task<PageResultDto<ScopedRoleDto>> GetHistoryAsync(Guid userId, [FromQuery] PageInput input,
        CancellationToken ct) => service.GetHistoryAsync(userId, input, ct);

    [HttpPost(Assignments)]
    public Task GrantAsync(Guid userId, [FromBody] GrantScopedRoleInput input, CancellationToken ct) =>
        service.GrantAsync(userId, input, ct);

    [HttpDelete(Assignments + "/{id:guid}")]
    public Task RevokeAsync(Guid userId, Guid id, CancellationToken ct) =>
        service.RevokeAsync(userId, id, ct);

    [HttpGet("role-scopes")]
    public Task<MyRoleScopesDto> GetMyScopesAsync(Guid? organizationId, CancellationToken ct) =>
        service.GetMyScopesAsync(organizationId, ct);
}
