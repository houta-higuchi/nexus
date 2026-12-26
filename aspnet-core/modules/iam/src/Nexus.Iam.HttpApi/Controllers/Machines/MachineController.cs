using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.Iam.Machines;
using Nexus.Iam.Registration;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi.Machines;

[RemoteService(Name = "Iam")]
[Route("api/iam/machines")]
[ServiceFilter(typeof(AdminFilter), Order = int.MinValue)]
[IgnoreAntiforgeryToken]
public class MachineController : AbpControllerBase, IMachineAppService
{
    private readonly IMachineAppService service;

    public MachineController(IMachineAppService service)
    {
        this.service = service;
    }

    [HttpGet("roles")]
    public Task<PageResultDto<MachineRoleDto>> GetRolesAsync([FromQuery] PageInput input, CancellationToken ct) =>
        service.GetRolesAsync(input, ct);

    [HttpGet]
    public Task<PageResultDto<MachineDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        service.GetListAsync(input, ct);

    [HttpPost]
    public Task<ClientSecretDto> CreateAsync([FromBody] CreateMachineInput input, CancellationToken ct) =>
        service.CreateAsync(input, ct);

    [HttpPut("{id:guid}")]
    public Task UpdateAsync(Guid id, [FromBody] UpdateMachineInput input, CancellationToken ct) =>
        service.UpdateAsync(id, input, ct);
}
