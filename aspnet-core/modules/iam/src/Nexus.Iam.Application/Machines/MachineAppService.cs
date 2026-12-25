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
    private readonly DelegationAccess delegation;
    private readonly IMachineRepository machines;
    private readonly AdministratorGuard guard;
    private readonly MachineManager manager;
    private readonly IdentitySecurityLogManager audit;
    private readonly IGuidGenerator ids;

    public MachineAppService(IAdminOperationAccess access, IMachineRepository machines, AdministratorGuard guard,
        MachineManager manager, IdentitySecurityLogManager audit, IGuidGenerator ids, DelegationAccess delegation)
    {
        this.access = access;
        this.delegation = delegation;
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
        var scope = await delegation.CurrentAsync(ct);
        var (total, rows) = await machines.ListAsync(input.GetOffset(), input.PageSize, ct, scope);
        return new PageResultDto<MachineDto>(total, rows.Select(m =>
            new MachineDto(m.Id, m.Name, m.Kind, m.ClientId, m.Application, m.RoleIds, m.Enabled, m.Version, m.OrganizationId)).ToList());
    }

    [DisableAuditing]
    public virtual async Task<ClientSecretDto> CreateAsync(CreateMachineInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct);
        await guard.LockAsync(ct);
        var identity = new MachineIdentity(ids.Create(), input.ClientId, input.Application, input.Name, input.Kind,
            input.OrganizationId);
        await RequireFactoryScopeAsync(identity, input.RoleIds, ct);
        var secret = await manager.RegisterAsync(identity, input.RoleIds, input.Enabled, ct);
        await RecordAsync(identity, "MachineCreated", "");
        return new ClientSecretDto(secret);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateMachineInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IMachineAppService>(ct, id);
        await guard.LockAsync(ct);
        var identity = await machines.FindAsync(id, ct) ?? throw new BusinessException(IamErrorCodes.Missing);
        await RequireFactoryScopeAsync(identity, input.RoleIds, ct);
        var before = Describe(identity);
        await manager.UpdateAsync(identity, input.Version, input.RoleIds, input.Enabled, ct);
        await RecordAsync(identity, "MachineChanged", before);
    }

    private async Task RequireFactoryScopeAsync(MachineIdentity identity, Guid[] roleIds, CancellationToken ct)
    {
        if (!identity.RequiresFactory() || await delegation.CurrentAsync(ct) is not { } scope) return;
        // The credential and role bindings are permanent, including roles retained when re-enabling a gateway.
        var affected = identity.RoleIds.Union(roleIds ?? []).ToArray();
        await delegation.RequireAsync(scope.StartsAt == null && scope.EndsAt == null &&
            identity.OrganizationId is { } factory && scope.OrganizationIds.Contains(factory) &&
            scope.Applications.Contains(identity.Application) && !affected.Except(scope.AssignableRoleIds).Any() &&
            await machines.WithinApplicationsAsync(identity.Kind, affected, scope.Applications, ct));
    }

    private static string Describe(MachineIdentity identity) =>
        $"{identity.Kind} {identity.ClientId} factory={identity.OrganizationId:D} enabled={identity.Enabled} roles={string.Join(",", identity.RoleIds)}";

    private Task RecordAsync(MachineIdentity identity, string action, string before) =>
        audit.SaveAsync(new AdminSecurityLogContext
        {
            Action = action, ClientId = identity.Application,
            ExtraProperties = { ["TargetId"] = identity.Id, ["Before"] = before, ["After"] = Describe(identity) }
        });
}
