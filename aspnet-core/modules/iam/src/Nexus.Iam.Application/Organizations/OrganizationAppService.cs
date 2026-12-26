using Nexus.Application.Contracts.Pagination;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp.Users;
using Volo.Abp.Application.Services;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public class OrganizationAppService : ApplicationService, IOrganizationAppService
{
    private readonly DelegationAccess delegation;
    private readonly IAdminOperationAccess authorization;
    private readonly IOrganizationRepository repository;
    private readonly IScopedRoleRepository roles;
    private readonly ICurrentUser actor;
    private readonly AdministratorGuard guard;
    private readonly TimeProvider time;
    private readonly IGuidGenerator ids;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public OrganizationAppService(
        DelegationAccess delegation,
        IAdminOperationAccess authorization,
        IOrganizationRepository repository,
        IScopedRoleRepository roles,
        ICurrentUser actor,
        AdministratorGuard guard,
        TimeProvider time,
        IGuidGenerator ids,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.delegation = delegation;
        this.authorization = authorization;
        this.repository = repository;
        this.roles = roles;
        this.actor = actor;
        this.guard = guard;
        this.time = time;
        this.ids = ids;
        this.audit = audit;
        this.mapper = mapper;
    }

    public virtual async Task<PageResultDto<OrganizationDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var scope = await delegation.CurrentAsync(ct);
        var (total, nodes) = await repository.ListAsync(input.GetOffset(), input.PageSize, ct, scope?.OrganizationIds);
        return new(total, nodes.Select(n => scope != null && n.ParentId is { } parent && !scope.OrganizationIds.Contains(parent)
            ? new OrganizationDto(n.Id, n.Name, n.Kind, null, n.Enabled, n.Version)
            : mapper.Map<Organization, OrganizationDto>(n)).ToList());
    }

    public virtual async Task CreateAsync(CreateOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        var tree = await repository.LockBranchAsync(null, input.ParentId, ct);
        var node = tree.Add(ids.Create(), input.Name, input.Kind, input.ParentId);
        await repository.AddAsync(node);
        await RecordAsync("OrganizationCreated", node.Id, "", Describe(node));
    }

    public virtual async Task MoveAsync(Guid id, MoveOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await guard.LockAsync(ct);
        var tree = await repository.LockBranchAsync(id, input.ParentId, ct);
        var node = tree.Require(id);
        var scope = await delegation.CurrentAsync(ct);
        if (scope != null)
            await delegation.RequireAsync(scope.OrganizationIds.Contains(id) &&
                (node.ParentId == null || scope.OrganizationIds.Contains(node.ParentId.Value)));
        node.RequireVersion(input.Version);
        var before = Describe(node);
        if (scope != null)
            await delegation.RequireAsync(input.ParentId is { } parent && scope.OrganizationIds.Contains(parent));
        if (node.ParentId != input.ParentId)
        {
            var member = await repository.GetMembershipAsync(actor.GetId(), ct);
            if (scope != null || member.OrganizationIds.Length != 0)
            {
                var context = new RowContext(actor.GetId(), member.PrimaryId, await roles.HierarchyAsync(ct), time);
                var branch = context.Subtree(id);
                await delegation.RequireAsync((scope == null || !branch.Except(scope.OrganizationIds).Any()) &&
                    !context.AffectsMembership(id, input.ParentId, member.OrganizationIds));
            }
        }
        tree.Move(id, input.ParentId);
        await RecordAsync("OrganizationMoved", id, before, Describe(node));
    }

    public virtual async Task DisableAsync(Guid id, DisableOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var tree = await repository.LockBranchAsync(id, null, ct);
        var node = tree.Require(id);
        var scope = await delegation.CurrentAsync(ct);
        if (scope != null)
            await delegation.RequireAsync(scope.OrganizationIds.Contains(id) &&
                (node.ParentId == null || scope.OrganizationIds.Contains(node.ParentId.Value)));
        node.RequireVersion(input.Version);
        var before = Describe(node);
        tree.Disable(id, await repository.HasMembersAsync(id, ct));
        await RecordAsync("OrganizationDisabled", id, before, Describe(node));
    }

    public virtual async Task<MembershipDto> GetMembershipAsync(Guid userId, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var scope = await delegation.UserAsync(userId, ct);
        var member = await repository.GetMembershipAsync(userId, ct);
        if (scope == null) return mapper.Map<UserMembership, MembershipDto>(member);
        var visible = member.OrganizationIds.Intersect(scope.OrganizationIds).ToArray();
        return new MembershipDto(userId, visible, [], member.PrimaryId is { } id && visible.Contains(id) ? id : null,
            member.Version);
    }

    public virtual async Task SetMembershipAsync(Guid userId, SetMembershipInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await ChangeMembershipAsync(userId, input, null, ct);
    }

    public virtual async Task TransferAsync(Guid userId, TransferInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await ChangeMembershipAsync(userId, input.Membership, input.PositionIds, ct);
    }

    private async Task ChangeMembershipAsync(Guid userId, SetMembershipInput input, Guid[]? positionIds, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        var scope = await delegation.UserAsync(userId, ct);
        var tree = await repository.LockAssignmentsAsync(input.OrganizationIds, ct);
        var member = await repository.GetMembershipAsync(userId, ct);
        if (scope != null)
            await delegation.RequireAsync(member.PositionIds.Length == 0 && positionIds is not { Length: > 0 } &&
                !member.OrganizationIds.Union(input.OrganizationIds).Except(scope.OrganizationIds).Any() &&
                !member.OrganizationIds.Except(input.OrganizationIds).Any());
        if (member.Version != input.Version)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var before = Describe(member);
        var positions = await repository.PositionsAsync(positionIds ?? member.PositionIds, ct);
        if (positionIds == null)
            positions = positions.Where(p => p.Enabled && input.OrganizationIds.Contains(p.OrganizationId)).ToArray();
        if (userId == actor.GetId())
            await delegation.RequireAsync(!input.OrganizationIds.Except(member.OrganizationIds).Any() &&
                (input.PrimaryId == null || input.PrimaryId == member.PrimaryId) &&
                positions.All(p => member.PositionIds.Contains(p.Id)));
        member.Transfer(tree, input.OrganizationIds, input.PrimaryId, positions);
        if (input.Version == 0) await repository.AddMembershipAsync(member);
        else
        {
            var departing = await roles.DepartingAsync(userId, member.OrganizationIds, ct);
            member.EndDepartedRoles(departing, actor.GetId(), time.GetUtcNow());
            foreach (var assignment in departing)
            {
                await RecordAsync("ScopedRoleRevoked", userId,
                    $"分配 {assignment.Id} · 组织 {assignment.OrganizationId} · 角色 {assignment.RoleId} · 离任", "");
            }
        }
        await RecordAsync("UserMembershipChanged", userId, before, Describe(member));
    }

    public virtual async Task<PageResultDto<PositionDto>> GetPositionsAsync(PageInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        if (await delegation.CurrentAsync(ct) != null) return new(0, []);
        var (total, positions) = await repository.ListPositionsAsync(input.GetOffset(), input.PageSize, ct);
        return new(total, positions.Select(mapper.Map<Position, PositionDto>).ToList());
    }

    public virtual async Task CreatePositionAsync(CreatePositionInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await guard.LockAsync(ct);
        var tree = await repository.LockAssignmentsAsync([input.OrganizationId], ct);
        tree.Require(input.OrganizationId);
        await RequireRolesAsync(input.RoleIds, ct);
        var position = new Position(ids.Create(), input.OrganizationId, input.Name, input.RoleIds);
        await repository.AddPositionAsync(position, ct);
        await RecordAsync("PositionCreated", position.Id, "", Describe(position));
    }

    public virtual async Task SetPositionRolesAsync(Guid id, SetPositionRolesInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await guard.LockAsync(ct);
        await repository.LockAssignmentsAsync([], ct);
        var position = (await repository.PositionsAsync([id], ct)).Single();
        var holder = await repository.GetMembershipAsync(actor.GetId(), ct);
        await delegation.RequireAsync(!holder.PositionIds.Contains(id) || !input.RoleIds.Except(position.RoleIds).Any());
        await RequireRolesAsync(input.RoleIds, ct);
        var before = Describe(position);
        position.SetRoles(input.RoleIds, input.Version);
        await RecordAsync("PositionRolesChanged", id, before, Describe(position));
    }

    public virtual async Task DisablePositionAsync(Guid id, DisablePositionInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await repository.LockAssignmentsAsync([], ct);
        var position = (await repository.PositionsAsync([id], ct)).Single();
        var before = Describe(position);
        position.Disable(input.Version);
        await RecordAsync("PositionDisabled", id, before, Describe(position));
    }

    private async Task RequireRolesAsync(Guid[] roleIds, CancellationToken ct)
    {
        var names = await repository.RoleNamesAsync(roleIds, ct);
        if (names.Count != roleIds.Distinct().Count())
            throw new BusinessException(IamErrorCodes.Missing);
        if (names.Values.Contains(AdministratorGuard.Role))
            throw new BusinessException(RoleErrorCodes.ProtectedRole);
    }

    private static string Describe(Position position) =>
        $"v{position.Version} {position.Name} · 组织 {position.OrganizationId} · 角色 {string.Join("、", position.RoleIds)} · {(position.Enabled ? "启用" : "停用")}";

    private static string Describe(Organization node) =>
        $"v{node.Version} {node.Name}（{node.Kind}） · 上级 {node.ParentId?.ToString() ?? "无"} · {(node.Enabled ? "启用" : "停用")}";

    private static string Describe(UserMembership member) =>
        $"v{member.Version} 主组织 {member.PrimaryId?.ToString() ?? "无"} · 兼职 {string.Join("、", member.OrganizationIds.Where(id => id != member.PrimaryId))} · 岗位 {string.Join("、", member.PositionIds)}";

    private Task RecordAsync(string action, Guid target, string before, string after) =>
        audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = action,
            ExtraProperties = { ["TargetId"] = target, ["Before"] = before, ["After"] = after }
        });
}
