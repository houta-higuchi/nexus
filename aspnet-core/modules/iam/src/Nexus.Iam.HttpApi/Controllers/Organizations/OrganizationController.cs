using Nexus.Application.Contracts.Pagination;
using Microsoft.AspNetCore.Mvc;
using Nexus.Iam.Organizations;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp;

namespace Nexus.Iam.HttpApi.Organizations;

[RemoteService(Name = "Iam")]
[Route("api/iam/organizations")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken] // Bearer only. The browser-facing BFF checks CSRF.
public class OrganizationController : AbpControllerBase, IOrganizationAppService
{
    private readonly IOrganizationAppService service;

    public OrganizationController(IOrganizationAppService service)
    {
        this.service = service;
    }

    [HttpGet]
    public Task<PageResultDto<OrganizationDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        service.GetListAsync(input, ct);

    [HttpPost]
    public Task CreateAsync([FromBody] CreateOrganizationInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("{id:guid}/parent")]
    public Task MoveAsync(Guid id, [FromBody] MoveOrganizationInput input, CancellationToken ct) =>
        service.MoveAsync(id, input, ct);

    [HttpPut("{id:guid}/disable")]
    public Task DisableAsync(Guid id, [FromBody] DisableOrganizationInput input, CancellationToken ct) =>
        service.DisableAsync(id, input, ct);

    [HttpGet("members/{userId:guid}")]
    public Task<MembershipDto> GetMembershipAsync(Guid userId, CancellationToken ct) =>
        service.GetMembershipAsync(userId, ct);

    [HttpPut("members/{userId:guid}")]
    public Task SetMembershipAsync(Guid userId, [FromBody] SetMembershipInput input, CancellationToken ct) =>
        service.SetMembershipAsync(userId, input, ct);

    [HttpGet("positions")]
    public Task<PageResultDto<PositionDto>> GetPositionsAsync([FromQuery] PageInput input, CancellationToken ct) =>
        service.GetPositionsAsync(input, ct);

    [HttpPost("positions")]
    public Task CreatePositionAsync([FromBody] CreatePositionInput input, CancellationToken ct) =>
        service.CreatePositionAsync(input, ct);

    [HttpPut("positions/{id:guid}/roles")]
    public Task SetPositionRolesAsync(Guid id, [FromBody] SetPositionRolesInput input, CancellationToken ct) =>
        service.SetPositionRolesAsync(id, input, ct);

    [HttpPut("positions/{id:guid}/disable")]
    public Task DisablePositionAsync(Guid id, [FromBody] DisablePositionInput input, CancellationToken ct) =>
        service.DisablePositionAsync(id, input, ct);

    [HttpPut("members/{userId:guid}/transfer")]
    public Task TransferAsync(Guid userId, [FromBody] TransferInput input, CancellationToken ct) =>
        service.TransferAsync(userId, input, ct);
}
