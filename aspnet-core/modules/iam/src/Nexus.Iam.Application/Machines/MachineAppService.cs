using Nexus.Application.Contracts.Pagination;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using PageLimits = Nexus.Iam.Pagination.PageLimits;
using Nexus.Iam.Registration;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Guids;
using Volo.Abp.Identity;

namespace Nexus.Iam.Machines;

public class MachineAppService : ApplicationService, IMachineAppService
{
    private readonly IAdminOperationAccess access;
    private readonly IMachineRepository machines;
    private readonly AdministratorGuard guard;
    private readonly MachineManager manager;
    private readonly IdentitySecurityLogManager audit;
    private readonly IGuidGenerator ids;

    public MachineAppService(IAdminOperationAccess access, IMachineRepository machines, AdministratorGuard guard,
        MachineManager manager, IdentitySecurityLogManager audit, IGuidGenerator ids)
    {
        this.access = access;
        this.machines = machines;
        this.guard = guard;
        this.manager = manager;
        this.audit = audit;
        this.ids = ids;
    }

    public virtual async Task<List<MachineRoleDto>> GetRolesAsync(int? page, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct);
        var rows = await machines.ChoicesAsync(PageLimits.Catalog(page), PageLimits.CatalogPageSize, ct);
        return rows.Select(r => new MachineRoleDto(r.RoleId, r.RoleName, r.MachineSubjects!)).ToList();
    }

    public virtual async Task<PageResultDto<MachineDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct);
        var (total, rows) = await machines.ListAsync(input.GetOffset(), input.PageSize, ct);
        return new PageResultDto<MachineDto>(total, rows.Select(m =>
            new MachineDto(m.Id, m.Name, m.Kind, m.ClientId, m.Application, m.RoleIds, m.Enabled, m.Version)).ToList());
    }

    [DisableAuditing]
    public virtual async Task<ClientSecretDto> CreateAsync(CreateMachineInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct);
        await guard.LockAsync(ct);
        var identity = new MachineIdentity(ids.Create(), input.ClientId, input.Application, input.Name, input.Kind);
        var secret = await manager.RegisterAsync(identity, input.RoleIds, input.Enabled, ct);
        await RecordAsync(identity, "MachineCreated", "");
        return new ClientSecretDto(secret);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateMachineInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct, id);
        await guard.LockAsync(ct);
        var identity = await machines.FindAsync(id, ct) ?? throw new BusinessException(IamErrorCodes.Missing);
        var before = Describe(identity);
        await manager.UpdateAsync(identity, input.Version, input.RoleIds, input.Enabled, ct);
        await RecordAsync(identity, "MachineChanged", before);
    }

    private static string Describe(MachineIdentity identity) =>
        $"{identity.Kind} {identity.ClientId} enabled={identity.Enabled} roles={string.Join(",", identity.RoleIds)}";

    private Task RecordAsync(MachineIdentity identity, string action, string before) =>
        audit.SaveAsync(new AdminSecurityLogContext
        {
            Action = action, ClientId = identity.Application,
            ExtraProperties = { ["TargetId"] = identity.Id, ["Before"] = before, ["After"] = Describe(identity) }
        });
}
