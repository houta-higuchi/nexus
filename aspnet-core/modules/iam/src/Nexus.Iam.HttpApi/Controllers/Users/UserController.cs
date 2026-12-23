using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Pagination;
using Nexus.Iam.Permissions;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Users;

[RemoteService(Name = "Iam")]
[Route("api/iam")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Authenticated exclusively by Bearer. The browser-facing BFF checks CSRF.
public class UserController : AbpControllerBase, IUserAppService
{
    private readonly IUserAppService service;

    public UserController(IUserAppService service)
    {
        this.service = service;
    }

    [HttpGet("users")]
    [IamPermission(IamPermissions.Users)]
    public Task<PageResultDto<UserSummaryDto>> GetListAsync(string? userName, int? page, int? pageSize, CancellationToken ct) =>
        service.GetListAsync(userName, page, pageSize, ct);

    [HttpPost("users")]
    [IamPermission(IamPermissions.Users)]
    public Task CreateAsync([FromBody] CreateUserInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("users/{id:guid}")]
    [IamPermission(IamPermissions.Users)]
    public Task UpdateAsync(Guid id, [FromBody] UpdateUserInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);

    [HttpPut("users/{id:guid}/active")]
    [IamPermission(IamPermissions.Users)]
    public Task SetActiveAsync(Guid id, [FromBody] SetUserActiveInput input, CancellationToken ct) =>
        service.SetActiveAsync(id, input, ct);

    [HttpPut("users/{id:guid}/unlock")]
    [IamPermission(IamPermissions.Users)]
    public Task UnlockAsync(Guid id, CancellationToken ct) =>
        service.UnlockAsync(id, ct);

    [HttpPut("users/{id:guid}/password")]
    [IamPermission(IamPermissions.Users)]
    public Task ResetPasswordAsync(Guid id, [FromBody] ResetUserPasswordInput input, CancellationToken ct) =>
        service.ResetPasswordAsync(id, input, ct);

    [HttpDelete("users/{id:guid}")]
    [IamPermission(IamPermissions.Users)]
    public Task DeleteAsync(Guid id, CancellationToken ct) =>
        service.DeleteAsync(id, ct);

    [HttpPost("users/{id:guid}/force-logout")]
    [IamPermission(IamPermissions.Users, DeniedAction = "ForceLogoutDenied")]
    public Task ForceLogoutAsync(Guid id, CancellationToken ct) =>
        service.ForceLogoutAsync(id, ct);

    [HttpPut("users/{id:guid}/roles")]
    [IamPermission(IamPermissions.Users, IamPermissions.Roles)]
    public Task AssignRolesAsync(Guid id, [FromBody] AssignUserRolesInput input, CancellationToken ct) =>
        service.AssignRolesAsync(id, input, ct);
}
