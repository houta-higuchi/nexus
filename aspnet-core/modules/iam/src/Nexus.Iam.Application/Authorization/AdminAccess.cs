using Nexus.Iam.Applications;
using Nexus.Iam.Roles;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

public sealed class AdminAccess : IAdminAccess, ITransientDependency
{
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly ICurrentUser actor;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public AdminAccess(
        ApplicationAccess access,
        IRoleRepository roles,
        ICurrentUser actor,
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
        var id = RequireActor();
        if (!await roles.IsActiveAsync(id, ct))
            throw new AbpAuthorizationException();

        var granted = await PermissionsAsync(id, "IAM", ct);
        if (!operations.All(granted.Contains))
            throw new AbpAuthorizationException();
    }

    public void RequireOwner(Guid? id)
    {
        if (RequireActor() != id)
            throw new AbpAuthorizationException();
    }

    private Guid RequireActor()
    {
        if (!actor.IsAuthenticated || actor.Id is not { } id)
            throw new AbpAuthorizationException();
        return id;
    }

    public Task RecordDenialAsync(string action, string? target) =>
        audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", ClientId = "IAM", Action = action, UserName = target
        });

    public async Task<List<ApplicationSummaryDto>> ApplicationsAsync(Guid userId, int page, CancellationToken ct)
    {
        return (await roles.AccessibleAsync(userId, page, ct))
            .Select(mapper.Map<BusinessApplication, ApplicationSummaryDto>).ToList();
    }

    public Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default)
    {
        return access.PermissionsAsync(userId, code, ct);
    }
}
