using Nexus.Application.Contracts.Pagination;
using Nexus.Application.Contracts.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    [HttpGet("roles/{id:guid}")]
    public Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct) => service.GetAsync(id, ct);

    [HttpGet("roles/{id:guid}/features/{application}")]
    public Task<RoleFeaturesDto> GetFeaturesAsync(Guid id, string application, CancellationToken ct) =>
        service.GetFeaturesAsync(id, application, ct);

    [HttpPost("roles/{id:guid}/features/{application}/options")]
    public Task<PermissionOptionsDto> GetOptionsAsync(Guid id, string application, [FromBody] PermissionOptionInput input,
        CancellationToken ct) => service.GetOptionsAsync(id, application, input, ct);

    [HttpPut("roles/{id:guid}/features/{application}")]
    public Task UpdateFeaturesAsync(Guid id, string application, [FromBody] UpdateFeaturesInput input, CancellationToken ct) =>
        service.UpdateFeaturesAsync(id, application, input, ct);

    [HttpGet("roles/assignable")]
    public Task<PageResultDto<RoleDetailDto>> GetAssignableAsync([FromQuery] PageInput input, CancellationToken ct) =>
        service.GetAssignableAsync(input, ct);

    [HttpGet("roles")]
    public Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct) =>
        service.GetListAsync(page, ct);

    [HttpGet("roles/permissions")]
    public Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct) =>
        service.GetPermissionsAsync(page, ct);

    [HttpPost("roles")]
    public Task CreateAsync([FromBody] CreateRoleInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("roles/{id:guid}")]
    public Task UpdateAsync(Guid id, [FromBody] UpdateRoleInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);

    [HttpDelete("roles/{id:guid}")]
    public Task DeleteAsync(Guid id, CancellationToken ct) =>
        service.DeleteAsync(id, ct);
}
