using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Permissions;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Roles;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Authenticated exclusively by Bearer. The browser-facing BFF checks CSRF.
public class RoleController : AbpControllerBase, IRoleAppService
{
    private readonly IRoleAppService service;

    public RoleController(IRoleAppService service)
    {
        this.service = service;
    }

    [HttpGet("roles")]
    [IamPermission(IamPermissions.Roles)]
    public Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct) =>
        service.GetListAsync(page, ct);

    [HttpGet("roles/permissions")]
    [IamPermission(IamPermissions.Roles)]
    public Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct) =>
        service.GetPermissionsAsync(page, ct);

    [HttpPost("roles")]
    [IamPermission(IamPermissions.Roles)]
    public Task CreateAsync([FromBody] CreateRoleInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("roles/{id:guid}")]
    [IamPermission(IamPermissions.Roles)]
    public Task UpdateAsync(Guid id, [FromBody] UpdateRoleInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);

    [HttpDelete("roles/{id:guid}")]
    [IamPermission(IamPermissions.Roles)]
    public Task DeleteAsync(Guid id, CancellationToken ct) =>
        service.DeleteAsync(id, ct);
}
