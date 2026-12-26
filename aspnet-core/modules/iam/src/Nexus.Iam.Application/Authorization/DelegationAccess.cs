using Nexus.Iam.Roles;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

public sealed class DelegationAccess : ITransientDependency
{
    private readonly ICurrentUser actor;
    private readonly IDelegationRepository repository;
    private readonly IAdminAccess access;
    private readonly TimeProvider clock;

    public DelegationAccess(ICurrentUser actor, IDelegationRepository repository, IAdminAccess access, TimeProvider clock)
    {
        this.actor = actor;
        this.repository = repository;
        this.access = access;
        this.clock = clock;
    }

    public Task<bool> IsPlatformAsync(CancellationToken ct) => repository.IsPlatformAsync(actor.GetId(), ct);

    public async Task RequireAsync(bool allowed)
    {
        if (allowed) return;
        await access.RecordDenialAsync("DelegationDenied", null);
        throw new AbpAuthorizationException();
    }

    public async Task RequireGlobalAssignmentAsync(Guid userId, string[]? roles, CancellationToken ct)
    {
        await RequireUnrestrictedAsync(ct);
        if (roles == null) return;
        if (actor.GetId() == userId)
            await RequireAsync(await repository.HasRolesAsync(userId, roles, ct));
        // A time-limited manager cannot stand in for a permanent platform administrator.
        if (roles.Contains(AdministratorGuard.Role))
            await RequireAsync(await repository.FindAsync(userId, ct) == null);
    }

    public Task<Guid[]> BeneficiaryRolesAsync(CancellationToken ct) =>
        repository.BeneficiaryRolesAsync(actor.GetId(), clock.GetUtcNow(), ct);

    public async Task<List<RoleFeatures>> BeneficiaryFeaturesAsync(string application, CancellationToken ct) =>
        await repository.FeaturesAsync(application, await BeneficiaryRolesAsync(ct), ct);

    public async Task RequirePolicyEditAsync(RowPolicy policy, AdminDelegation? boundary, CancellationToken ct)
    {
        var held = await BeneficiaryRolesAsync(ct);
        const int size = 256;
        for (var offset = 0; ; offset += size)
        {
            var references = await repository.PolicyRolesAsync(policy.Application, policy.Scope, offset, size, ct);
            await RequireAsync(!references.Intersect(held).Any() &&
                (boundary == null || !references.Except(boundary.RoleIds).Any()));
            if (references.Length < size) return;
        }
    }

    public async Task RequireApiChangeAsync(PermissionManifest current, PermissionManifest next,
        string[] codes, AdminDelegation? boundary, CancellationToken ct)
    {
        var grants = await BeneficiaryFeaturesAsync(current.Application, ct);
        var held = grants.SelectMany(role => role.Features).ToHashSet(StringComparer.Ordinal);
        var previous = current.Effective().GetProperty("apis").EnumerateArray()
            .ToDictionary(api => api.GetProperty("code").GetString()!);
        var changed = codes.ToHashSet(StringComparer.Ordinal);
        var affected = new HashSet<string>(StringComparer.Ordinal);
        foreach (var api in next.Effective().GetProperty("apis").EnumerateArray())
        {
            var code = api.GetProperty("code").GetString()!;
            if (!changed.Contains(code)) continue;
            var before = previous[code];
            await RequireAsync(!FeatureRule.MayExpand(before, api, held));
            if (boundary == null) continue;
            await RequireAsync(api.GetProperty("mode").GetString() == "feature");
            affected.UnionWith(FeatureRule.Leaves(before.GetProperty("linkedFeatures")));
            affected.UnionWith(FeatureRule.Leaves(api.GetProperty("linkedFeatures")));
            if (api.TryGetProperty("requiredFeatures", out var required))
                affected.UnionWith(FeatureRule.Leaves(required));
        }
        if (boundary != null)
            await RequireAsync(!await repository.HasOtherRolesAsync(current.Application, affected.ToArray(),
                boundary.RoleIds, ct));
    }

    public async Task RequireBusinessRoleAsync(Guid roleId, CancellationToken ct) =>
        await RequireAsync(await repository.IsBusinessRoleAsync(roleId, ct));

    public async Task RequireUnrestrictedAsync(CancellationToken ct) =>
        await RequireAsync(await CurrentAsync(ct) == null);

    public async Task<AdminDelegation?> UserAsync(Guid userId, CancellationToken ct)
    {
        var scope = await CurrentAsync(ct);
        if (scope != null)
            await RequireAsync(scope.UserIds.Contains(userId) && !await repository.IsPlatformAsync(userId, ct));
        return scope;
    }

    public async Task<AdminDelegation?> ApplicationAsync(string application, CancellationToken ct)
    {
        var scope = await CurrentAsync(ct);
        await RequireAsync(scope == null || scope.Applications.Contains(application));
        return scope;
    }

    public async Task<AdminDelegation?> CurrentAsync(CancellationToken ct)
    {
        var scope = await repository.FindAsync(actor.GetId(), ct);
        if (scope != null)
        {
            var now = clock.GetUtcNow();
            await RequireAsync(scope.StartsAt == null || scope.StartsAt <= now && now < scope.EndsAt);
        }
        return scope;
    }
}
