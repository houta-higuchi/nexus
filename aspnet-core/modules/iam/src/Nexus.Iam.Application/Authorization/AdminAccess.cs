using System.Reflection;
using Nexus.Application.Contracts.Authorization;
using Volo.Abp.Application.Services;
using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.Roles;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminAccess), typeof(IAdminOperationAccess))]
public sealed class AdminAccess : IAdminOperationAccess, ITransientDependency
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

    public Task RequireAsync(CancellationToken ct, params string[] operations) =>
        CheckAsync(new OperationPermissionAttribute(operations), null, ct);

    public Task<IReadOnlySet<string>> RequireEndpointAsync(MethodInfo action, Guid? target, CancellationToken ct) =>
        CheckAsync(OperationPermissionAttribute.FindForImplementation<IApplicationService>(action), target, ct);

    public Task RequireOperationAsync<TContract>(CancellationToken ct, Guid? target, string operation)
        where TContract : IApplicationService =>
        CheckAsync(OperationPermissionAttribute.Find<TContract>(operation), target, ct);

    private async Task<IReadOnlySet<string>> CheckAsync(OperationPermissionAttribute? requirement, Guid? target, CancellationToken ct)
    {
        var id = RequireActor();
        if (requirement == null) throw new AbpAuthorizationException();

        if (await roles.IsActiveAsync(id, ct))
        {
            var grants = await PermissionsAsync(id, "IAM", ct);
            if (requirement.IsGranted(grants)) return grants;
        }

        if (requirement.DeniedAction is { } action)
            await RecordDenialAsync(action, target?.ToString() ?? actor.UserName);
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
        audit.SaveAsync(new AdminSecurityLogContext(denied: true)
        {
            ClientId = "IAM", Action = action, UserName = target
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
