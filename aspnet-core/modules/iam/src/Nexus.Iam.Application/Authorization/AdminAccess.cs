using Nexus.Iam.Applications;
using Nexus.Iam.Roles;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.Authorization;

public sealed class AdminAccess : IAdminAccess, ITransientDependency
{
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly Volo.Abp.Users.ICurrentUser actor;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public AdminAccess(
        ApplicationAccess access,
        IRoleRepository roles,
        Volo.Abp.Users.ICurrentUser actor,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.access = access;
        this.roles = roles;
        this.actor = actor;
        this.audit = audit;
        this.mapper = mapper;
    }

    public async Task RequireAsync(CancellationToken ct, params string[] operations)
    {
        if (actor.IsAuthenticated && actor.Id is { } id)
        {
            if (await roles.IsActiveAsync(id, ct)
                && operations.All((await PermissionsAsync(id, "IAM", ct)).Contains)) return;
        }
        throw new Volo.Abp.Authorization.AbpAuthorizationException();
    }

    public Task RecordDenialAsync(string action, string? target) =>
        audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM", Action = action, UserName = target
        });

    public void RequireOwner(Guid? id)
    {
        if (!actor.IsAuthenticated || actor.Id == null || actor.Id != id)
            throw new Volo.Abp.Authorization.AbpAuthorizationException();
    }

    public async Task<List<ApplicationSummaryDto>> ApplicationsAsync(Guid userId, int page, CancellationToken ct)
    {
        return (await roles.AccessibleAsync(userId, page, ct))
            .Select(mapper.Map<BusinessApplication, ApplicationSummaryDto>).ToList();
    }

    public async Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default)
    {
        return await access.PermissionsAsync(userId, code, ct);
    }
}
