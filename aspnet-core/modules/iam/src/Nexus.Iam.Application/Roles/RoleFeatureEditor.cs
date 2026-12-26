using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;

namespace Nexus.Iam.Roles;

public sealed class RoleFeatureEditor : ITransientDependency
{
    private readonly BusinessOptions business;
    private readonly DelegationAccess delegation;
    private readonly IGuidGenerator ids;
    private readonly IScopedRoleRepository scoped;
    private readonly IManifestRepository manifests;
    private readonly AdministratorGuard guard;
    private readonly IRoleRepository repository;
    private readonly IdentitySecurityLogManager audit;

    public RoleFeatureEditor(BusinessOptions business, DelegationAccess delegation, IGuidGenerator ids,
        IScopedRoleRepository scoped, IManifestRepository manifests, AdministratorGuard guard,
        IRoleRepository repository, IdentitySecurityLogManager audit)
    {
        this.business = business;
        this.delegation = delegation;
        this.ids = ids;
        this.scoped = scoped;
        this.manifests = manifests;
        this.guard = guard;
        this.repository = repository;
        this.audit = audit;
    }

    internal async Task<List<RowPolicy>> VisiblePoliciesAsync(RoleFeatures state, AdminDelegation? boundary, CancellationToken ct)
    {
        var policies = await repository.PoliciesAsync(state.Application, ct);
        if (boundary == null) return policies;
        var ids = boundary.PolicyIds.ToHashSet();
        policies.RemoveAll(p => !ids.Contains(p.Id));
        await delegation.RequireAsync(WithinPolicies(state.ReadScopes().Values, policies));
        return policies;
    }

    private static bool WithinPolicies(IEnumerable<string> scopes, List<RowPolicy> policies) =>
        !scopes.Where(s => s?.StartsWith("policy:", StringComparison.Ordinal) == true)
            .Except(policies.Select(p => p.Scope)).Any();

    internal async Task<RoleFeatures> FeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        var name = await scoped.RoleNameAsync(id, ct);
        return await repository.FeaturesAsync(id, application, ct) ?? new RoleFeatures(id, name, application);
    }

    private static string Describe(RoleFeatures role) => string.Join(", ", role.Features
            .Concat((role.MachineSubjects ?? []).Select(kind => $"subject={kind}")).Concat(
            role.ReadScopes().OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));

    internal async Task<(RoleFeatures State, RowPolicy? Policy, string Before)> PrepareAsync(
        Guid id, string application, UpdateFeaturesInput input, bool preview, CancellationToken ct)
    {
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        var state = await FeaturesAsync(id, application, ct);
        if (preview) state = state.Draft();
        var before = Describe(state);
        var policies = await VisiblePoliciesAsync(state, boundary, ct);
        RowPolicy? policy = null;
        if (input.Policy is { } edit)
        {
            policy = policies.SingleOrDefault(p => p.Name == edit.Name);
            await delegation.RequireAsync(policy != null || boundary == null);
            if (policy == null)
            {
                policy = new RowPolicy(preview ? Guid.Empty : ids.Create(), application, edit.Name);
                policies.Add(policy);
            }
            else if (preview)
            {
                var index = policies.IndexOf(policy);
                policies[index] = policy = policy.Draft();
            }
            if (!input.Scopes.ContainsValue(policy.Scope)) throw new BusinessException(IamErrorCodes.InvalidRequest);
        }
        if (boundary != null)
            await delegation.RequireAsync(WithinPolicies(input.Scopes.Values, policies) && input.MachineSubjects.Length == 0 &&
                state.MachineSubjects is not { Length: > 0 });
        var active = await manifests.CurrentAsync(application, ct);
        if (input.Features != null && state.MayExpand(input.Features, input.Scopes, input.Reads, input.Writes, input.Exports, input.Queries))
            await delegation.RequireAsync(!(await delegation.BeneficiaryRolesAsync(ct)).Contains(id));
        if (policy is { Version: > 0 })
            await delegation.RequirePolicyEditAsync(policy, boundary, ct);
        state.Replace(active, input.Revision, input.Features, input.Scopes,
            input.MachineSubjects, input.Reads, policies, input.Writes, input.Exports, input.Queries);
        policy?.Replace(input.Policy!.Version, input.Policy.Condition);
        await business.ValidateAsync(active, boundary, input.Scopes, policies, ct);
        return (state, policy, before);
    }

    internal async Task LockAsync(string application, CancellationToken ct)
    {
        await guard.LockAsync(ct);
        if (!await manifests.LockApplicationAsync(application, ct)) throw new BusinessException(IamErrorCodes.Missing);
    }

    internal async Task SaveAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct)
    {
        await LockAsync(application, ct);
        await SaveLockedAsync(id, application, input, ct);
    }

    internal async Task SaveLockedAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct)
    {
        var (state, policy, before) = await PrepareAsync(id, application, input, false, ct);
        if (policy != null)
        {
            if (policy.Version == 1) await repository.AddAsync(policy);
            await audit.SaveAsync(new AdminSecurityLogContext
            {
                ClientId = application, Action = "DataPolicyChanged",
                ExtraProperties = { ["TargetId"] = policy.Id, ["Before"] = input.Policy!.Version.ToString(),
                    ["After"] = policy.Version.ToString() }
            });
        }
        if (state.Version == 1) await repository.AddAsync(state);
        if (application == "IAM") await guard.RequireManagementAsync(ct);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = application, Action = "RoleFeaturesChanged",
            ExtraProperties = { ["TargetId"] = id, ["Role"] = state.RoleName,
                ["Before"] = before, ["After"] = Describe(state) }
        });
    }
}
