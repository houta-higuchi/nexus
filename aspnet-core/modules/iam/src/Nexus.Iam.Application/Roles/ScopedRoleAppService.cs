using Nexus.Application.Contracts.Pagination;
using PageLimits = Nexus.Iam.Pagination.PageLimits;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Organizations;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Users;

namespace Nexus.Iam.Roles;

public class ScopedRoleAppService : ApplicationService, IScopedRoleAppService
{
    private readonly DelegationAccess delegation;
    private readonly IAdminOperationAccess authorization;
    private readonly ICurrentUser actor;
    private readonly AdministratorGuard guard;
    private readonly IOrganizationRepository organizations;
    private readonly IScopedRoleRepository roles;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;
    private readonly IGuidGenerator ids;
    private readonly TimeProvider time;
    private readonly IdentitySecurityLogManager audit;

    public ScopedRoleAppService(DelegationAccess delegation, IAdminOperationAccess authorization, ICurrentUser actor, AdministratorGuard guard,
        IOrganizationRepository organizations, IScopedRoleRepository roles, IObjectMapper<NexusIamApplicationModule> mapper,
        IGuidGenerator ids, TimeProvider time, IdentitySecurityLogManager audit)
    {
        this.delegation = delegation;
        this.authorization = authorization;
        this.actor = actor;
        this.guard = guard;
        this.organizations = organizations;
        this.roles = roles;
        this.mapper = mapper;
        this.ids = ids;
        this.time = time;
        this.audit = audit;
    }

    public virtual async Task<List<ScopedRoleDto>> GetAssignmentsAsync(Guid userId, int? page, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IScopedRoleAppService>(ct);
        var scope = await delegation.UserAsync(userId, ct);
        await organizations.GetMembershipAsync(userId, ct);
        var assignments = await roles.ListAsync(userId, PageLimits.Catalog(page), PageLimits.CatalogPageSize, ct, scope);
        return assignments.Select(mapper.Map<ScopedRoleAssignment, ScopedRoleDto>).ToList();
    }

    public virtual async Task<PageResultDto<ScopedRoleDto>> GetHistoryAsync(
        Guid userId, PageInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IScopedRoleAppService>(ct);
        var scope = await delegation.UserAsync(userId, ct);
        await organizations.GetMembershipAsync(userId, ct);
        var history = await roles.HistoryAsync(userId, input.GetOffset(), input.PageSize, ct, scope);
        return new PageResultDto<ScopedRoleDto>(
            history.Total, history.Items.Select(mapper.Map<ScopedRoleAssignment, ScopedRoleDto>).ToList());
    }

    public virtual async Task GrantAsync(Guid userId, GrantScopedRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IScopedRoleAppService>(ct);
        await delegation.RequireAsync(userId != actor.GetId());
        await guard.LockAsync(ct);
        if (await delegation.UserAsync(userId, ct) is { } scope)
        {
            await delegation.RequireAsync(scope.AllowsAssignment(input.OrganizationId, input.RoleId, input.StartsAt, input.EndsAt));
            await delegation.RequireBusinessRoleAsync(input.RoleId, ct);
        }
        var tree = await organizations.LockAssignmentsAsync([input.OrganizationId], ct);
        var member = await organizations.GetMembershipAsync(userId, ct);
        var roleName = await roles.RoleNameAsync(input.RoleId, ct);
        var assignment = ScopedRoleAssignment.Grant(ids.Create(), member, input.Version, input.OrganizationId,
            input.RoleId, roleName, actor.GetId(), input.Reason, time.GetUtcNow(), input.StartsAt, input.EndsAt);
        tree.Require(input.OrganizationId);
        await roles.AddAsync(assignment, ct);
        await RecordAsync(assignment);
    }

    public virtual async Task RevokeAsync(Guid userId, Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IScopedRoleAppService>(ct);
        await guard.LockAsync(ct);
        var scope = await delegation.UserAsync(userId, ct);
        await organizations.LockAssignmentsAsync([], ct);
        var assignment = await roles.GetAsync(userId, id, ct);
        if (scope != null)
            await delegation.RequireAsync(scope.AllowsAssignment(assignment.OrganizationId, assignment.RoleId,
                assignment.StartsAt, assignment.EndsAt));
        assignment.Revoke(actor.GetId(), time.GetUtcNow());
        await RecordAsync(assignment);
    }

    public virtual async Task<MyRoleScopesDto> GetMyScopesAsync(Guid? organizationId, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IScopedRoleAppService>(ct);
        var memberships = await roles.OrganizationsAsync(actor.GetId(), ct);
        if (organizationId.HasValue && !memberships.ContainsKey(organizationId.Value))
            throw new BusinessException(OrganizationErrorCodes.InvalidMembership);
        var sources = await roles.SourcesAsync(actor.GetId(), ct);
        return new MyRoleScopesDto(memberships, RoleScope.Features(sources, organizationId));
    }

    private Task RecordAsync(ScopedRoleAssignment assignment)
    {
        var grant = assignment.RevokedAt == null;
        var detail = $"分配 {assignment.Id} · 组织 {assignment.OrganizationId} · 角色 {assignment.RoleId}";
        return audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = grant ? "ScopedRoleGranted" : "ScopedRoleRevoked",
            ExtraProperties =
            {
                ["TargetId"] = assignment.UserId, ["RoleId"] = assignment.RoleId,
                ["Before"] = grant ? "" : detail, ["After"] = grant ? detail : ""
            }
        });
    }
}
