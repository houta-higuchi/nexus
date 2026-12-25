using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Users;
using Nexus.Iam.Pagination;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Nexus.Iam.Roles;

public class DelegationAppService : ApplicationService, IDelegationAppService
{
    private readonly IAdminOperationAccess access;
    private readonly DelegationAccess delegation;
    private readonly ICurrentUser actor;
    private readonly IDelegationRepository repository;
    private readonly AdministratorGuard guard;
    private readonly IdentitySecurityLogManager audit;

    public DelegationAppService(IAdminOperationAccess access, DelegationAccess delegation, ICurrentUser actor,
        IDelegationRepository repository, AdministratorGuard guard, IdentitySecurityLogManager audit)
    {
        this.access = access;
        this.delegation = delegation;
        this.actor = actor;
        this.repository = repository;
        this.guard = guard;
        this.audit = audit;
    }

    public virtual async Task<List<DelegationPolicyDto>> GetPoliciesAsync(int? page, CancellationToken ct)
    {
        await access.RequireOperationAsync<IDelegationAppService>(ct);
        await delegation.RequireAsync(await repository.IsPlatformAsync(actor.GetId(), ct));
        var size = PageLimits.CatalogPageSize;
        return (await repository.PoliciesAsync((PageLimits.Catalog(page) - 1) * size, size, ct))
            .Select(p => new DelegationPolicyDto(p.Id, p.Application, p.Name)).ToList();
    }

    public virtual async Task<DelegationDto> GetAsync(Guid id, CancellationToken ct)
    {
        await access.RequireOperationAsync<IDelegationAppService>(ct);
        await delegation.RequireAsync(await repository.IsPlatformAsync(actor.GetId(), ct));
        var scope = await repository.FindAsync(id, ct);
        return scope == null ? new DelegationDto([], [], [], [], [], [], null, null, 0) :
            new DelegationDto(scope.UserIds, scope.OrganizationIds, scope.RoleIds, scope.AssignableRoleIds,
                scope.Applications, scope.PolicyIds, scope.StartsAt, scope.EndsAt, scope.Version);
    }

    public virtual async Task SetAsync(Guid id, SetDelegationInput input, CancellationToken ct)
    {
        await access.RequireOperationAsync<IDelegationAppService>(ct);
        await guard.LockAsync(ct);
        await delegation.RequireAsync(id != actor.GetId() && await repository.IsPlatformAsync(actor.GetId(), ct)
            && !await repository.IsPlatformAsync(id, ct));
        if (input.StartsAt.HasValue != input.EndsAt.HasValue || input.StartsAt >= input.EndsAt ||
            input.StartsAt?.Ticks % TimeSpan.TicksPerMicrosecond > 0 ||
            input.EndsAt?.Ticks % TimeSpan.TicksPerMicrosecond > 0 ||
            input.Version is < 0 or int.MaxValue || input.UserIds.Contains(id))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var scope = new AdminDelegation(id, input.UserIds, input.OrganizationIds, input.RoleIds,
            input.AssignableRoleIds, input.Applications, input.PolicyIds, input.StartsAt, input.EndsAt, input.Version + 1);
        await repository.SaveAsync(scope, ct);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = "AdminDelegationChanged",
            ExtraProperties = { ["TargetId"] = id, ["Before"] = input.Version.ToString(), ["After"] = scope.Version.ToString() }
        });
    }
}
