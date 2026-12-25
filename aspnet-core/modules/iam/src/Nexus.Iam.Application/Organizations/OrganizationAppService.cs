using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Nexus.Iam.Roles;
using Volo.Abp.Users;
using Volo.Abp.Application.Services;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public class OrganizationAppService : ApplicationService, IOrganizationAppService
{
    private readonly IAdminOperationAccess authorization;
    private readonly IOrganizationRepository repository;
    private readonly IScopedRoleRepository roles;
    private readonly ICurrentUser actor;
    private readonly TimeProvider time;
    private readonly IGuidGenerator ids;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public OrganizationAppService(
        IAdminOperationAccess authorization,
        IOrganizationRepository repository,
        IScopedRoleRepository roles,
        ICurrentUser actor,
        TimeProvider time,
        IGuidGenerator ids,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.authorization = authorization;
        this.repository = repository;
        this.roles = roles;
        this.actor = actor;
        this.time = time;
        this.ids = ids;
        this.audit = audit;
        this.mapper = mapper;
    }

    public virtual async Task<List<OrganizationDto>> GetListAsync(int? page, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var nodes = await repository.ListAsync(PageLimits.Catalog(page), PageLimits.CatalogPageSize, ct);
        return nodes.Select(mapper.Map<Organization, OrganizationDto>).ToList();
    }

    public virtual async Task CreateAsync(CreateOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var tree = await repository.LockBranchAsync(null, input.ParentId, ct);
        var node = tree.Add(ids.Create(), input.Name, input.Kind, input.ParentId);
        await repository.AddAsync(node);
        await RecordAsync("OrganizationCreated", node.Id, "", Describe(node));
    }

    public virtual async Task MoveAsync(Guid id, MoveOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var tree = await repository.LockBranchAsync(id, input.ParentId, ct);
        var node = tree.Require(id);
        node.RequireVersion(input.Version);
        var before = Describe(node);
        tree.Move(id, input.ParentId);
        await RecordAsync("OrganizationMoved", id, before, Describe(node));
    }

    public virtual async Task DisableAsync(Guid id, DisableOrganizationInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var tree = await repository.LockBranchAsync(id, null, ct);
        var node = tree.Require(id);
        node.RequireVersion(input.Version);
        var before = Describe(node);
        tree.Disable(id, await repository.HasMembersAsync(id, ct));
        await RecordAsync("OrganizationDisabled", id, before, Describe(node));
    }

    public virtual async Task<MembershipDto> GetMembershipAsync(Guid userId, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        return mapper.Map<UserMembership, MembershipDto>(await repository.GetMembershipAsync(userId, ct));
    }

    public virtual async Task SetMembershipAsync(Guid userId, SetMembershipInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IOrganizationAppService>(ct);
        var tree = await repository.LockAssignmentsAsync(input.OrganizationIds, ct);
        var member = await repository.GetMembershipAsync(userId, ct);
        if (member.Version != input.Version)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var before = Describe(member);
        member.Assign(tree, input.OrganizationIds, input.PrimaryId);
        if (input.Version == 0) await repository.AddMembershipAsync(member);
        else
        {
            var departing = await roles.DepartingAsync(userId, member.OrganizationIds, ct);
            foreach (var assignment in departing)
            {
                assignment.Revoke(actor.GetId(), time.GetUtcNow());
                await RecordAsync("ScopedRoleRevoked", userId,
                    $"分配 {assignment.Id} · 组织 {assignment.OrganizationId} · 角色 {assignment.RoleId} · 离任", "");
            }
        }
        await RecordAsync("UserMembershipChanged", userId, before, Describe(member));
    }

    private static string Describe(Organization node) =>
        $"v{node.Version} {node.Name}（{node.Kind}） · 上级 {node.ParentId?.ToString() ?? "无"} · {(node.Enabled ? "启用" : "停用")}";

    private static string Describe(UserMembership member) =>
        $"v{member.Version} 主组织 {member.PrimaryId?.ToString() ?? "无"} · 兼职 {string.Join("、", member.OrganizationIds.Where(id => id != member.PrimaryId))}";

    private Task RecordAsync(string action, Guid target, string before, string after) =>
        audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = action,
            ExtraProperties = { ["TargetId"] = target, ["Before"] = before, ["After"] = after }
        });
}
