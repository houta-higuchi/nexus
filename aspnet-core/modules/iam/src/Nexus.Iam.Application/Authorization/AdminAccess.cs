using Nexus.Application.Authorization;
using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Applications;
using Nexus.Iam.Auditing;
using Nexus.Iam.Roles;
using Nexus.Iam.Manifests;
using System.Collections.Frozen;
using System.Reflection;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.ObjectMapping;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

[ExposeServices(typeof(IAdminAccess), typeof(IAdminOperationAccess), typeof(AdminAccess))]
public sealed class AdminAccess : IAdminOperationAccess, IScopedDependency
{
    private readonly AuthorizationExecution<Snapshot> execution = new AuthorizationExecution<Snapshot>();
    private readonly AuthorizationExecution<RowAuthorization> rows;
    private readonly IAdminDecision decisions;
    private readonly ICurrentTenant tenant;
    private readonly ApplicationAccess access;
    private readonly IRoleRepository roles;
    private readonly IManifestRepository manifests;
    private readonly IScopedRoleRepository scoped;
    private readonly ICurrentUser actor;
    private readonly IdentitySecurityLogManager audit;
    private readonly IObjectMapper<NexusIamApplicationModule> mapper;

    public AdminAccess(
        AuthorizationExecution<RowAuthorization> rows,
        IAdminDecision decisions,
        ICurrentTenant tenant,
        ApplicationAccess access,
        IRoleRepository roles,
        IManifestRepository manifests,
        IScopedRoleRepository scoped,
        ICurrentUser actor,
        IdentitySecurityLogManager audit,
        IObjectMapper<NexusIamApplicationModule> mapper)
    {
        this.rows = rows;
        this.decisions = decisions;
        this.tenant = tenant;
        this.access = access;
        this.roles = roles;
        this.manifests = manifests;
        this.scoped = scoped;
        this.actor = actor;
        this.audit = audit;
        this.mapper = mapper;
    }

    public Task RequireAsync(CancellationToken ct, params string[] operations) =>
        CheckAsync(new OperationPermissionAttribute(operations), null, ct);

    public Task<IReadOnlySet<string>> RequireEndpointAsync(MethodInfo action, Guid? target, CancellationToken ct) =>
        CheckAsync(OperationPermissionAttribute.FindForImplementation<IApplicationService>(action), target, ct,
            OperationPermissionAttribute.FindContract<IApplicationService>(action));

    public async Task<TResult> ExecuteEndpointAsync<TResult>(MethodInfo action, Guid? target, CancellationToken ct,
        Func<Task<TResult>> execute, Guid? organization = null)
    {
        var contract = OperationPermissionAttribute.FindContract<IApplicationService>(action)
            ?? throw new AbpAuthorizationException();
        var grants = await CheckAsync(OperationPermissionAttribute.FindForImplementation<IApplicationService>(action),
            target, ct, contract, organization);
        var snapshot = new Snapshot(RequireActor(), tenant.Id, contract, target, grants);
        if (grants is RowGrants scoped)
            return await rows.RunAsync(scoped.Rows, () => execution.RunAsync(snapshot, execute));
        return await execution.RunAsync(snapshot, execute);
    }

    public Task RequireOperationAsync<TContract>(CancellationToken ct, Guid? target = null,
        [System.Runtime.CompilerServices.CallerMemberName] string operation = "")
        where TContract : IApplicationService
    {
        ct.ThrowIfCancellationRequested();
        var requirement = OperationPermissionAttribute.Find<TContract>(operation);
        if (execution.Current is not { } snapshot)
            return CheckAsync(requirement, target, ct, requirement == null ? null : typeof(TContract).GetMethod(operation));

        if (snapshot.Actor != RequireActor() || snapshot.Tenant != tenant.Id ||
            snapshot.Contract.DeclaringType != typeof(TContract) || snapshot.Contract.Name != operation ||
            target != null && target != snapshot.Target || requirement?.IsGranted(snapshot.Grants) != true)
            throw new AbpAuthorizationException();
        return Task.CompletedTask;
    }

    internal async Task<RowAuthorization?> RequireRowsAsync<TContract>(CancellationToken ct, Guid? target = null,
        [System.Runtime.CompilerServices.CallerMemberName] string operation = "") where TContract : IApplicationService
    {
        if (execution.Current != null)
        {
            await RequireOperationAsync<TContract>(ct, target, operation);
            return rows.Current;
        }

        // Direct application calls have no endpoint frame. Keep their own decision for this invocation only.
        var grants = await CheckAsync(OperationPermissionAttribute.Find<TContract>(operation), target, ct,
            typeof(TContract).GetMethod(operation));
        return (grants as RowGrants)?.Rows;
    }

    private sealed class Snapshot
    {
        public readonly Guid Actor;
        public readonly Guid? Tenant;
        public readonly MethodInfo Contract;
        public readonly Guid? Target;
        public readonly FrozenSet<string> Grants;

        public Snapshot(Guid actor, Guid? tenant, MethodInfo contract, Guid? target, IReadOnlySet<string> grants)
        {
            Actor = actor;
            Tenant = tenant;
            Contract = contract;
            Target = target;
            Grants = grants.ToFrozenSet(StringComparer.Ordinal);
        }
    }

    private async Task<IReadOnlySet<string>> CheckAsync(OperationPermissionAttribute? requirement, Guid? target,
        CancellationToken ct, MethodInfo? contract = null, Guid? organization = null)
    {
        var id = RequireActor();
        if (requirement == null) throw new AbpAuthorizationException();

        var grants = await decisions.DecideAsync(id, requirement, contract, ct, organization);
        if (grants != null) return grants;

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

    public async Task<HashSet<string>> PermissionsAsync(Guid userId, string code, CancellationToken ct = default)
    {
        var grants = await access.PermissionsAsync(userId, code, ct);
        if (code != "IAM" || !grants.Contains("IAM.Access")) return grants;
        foreach (var manifest in (await manifests.CurrentAsync(code, ct)).Where(IamMigration.IsActive))
        {
            var profiles = manifest.Module == IamMigration.Profiles;
            grants.Add(profiles ? "IAM.Profiles.Active" : "IAM.Management.Active");
            var features = profiles ? IamMigration.ProfileFeatures(await scoped.SourcesAsync(userId, ct))
                : await roles.DirectFeaturesAsync(userId, code, ct);
            foreach (var api in manifest.Effective().GetProperty("apis").EnumerateArray())
            {
                var operation = api.GetProperty("operation").GetString()!;
                var required = profiles ? new[] { ApplicationGrants.Users } : IamMigration.Required(operation);
                if (required.Length > 0 && required.All(grants.Contains) && FeatureRule.Allows(api, operation, features))
                    grants.Add(operation);
            }
        }
        return grants;
    }
}
