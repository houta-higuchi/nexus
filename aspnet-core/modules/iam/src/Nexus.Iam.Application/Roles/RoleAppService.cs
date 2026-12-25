using Nexus.Application.Contracts.Authorization;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;
using Nexus.Iam.Auditing;
using Nexus.Iam.Authorization;
using Nexus.Iam.Errors;
using Nexus.Iam.Pagination;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using Volo.Abp.Guids;
using static Nexus.Iam.Errors.RoleErrorCodes;

namespace Nexus.Iam.Roles;

public class RoleAppService : ApplicationService, IRoleAppService
{
    private readonly BusinessOptions business;
    private readonly DelegationAccess delegation;
    private readonly IGuidGenerator ids;
    private readonly IScopedRoleRepository scoped;
    private readonly IManifestRepository manifests;
    private readonly AdministratorGuard guard;
    private readonly ICurrentUser actor;
    private readonly RoleManager roles;
    private readonly IRoleRepository repository;
    private readonly IAdminOperationAccess authorization;
    private readonly IdentitySecurityLogManager audit;

    public RoleAppService(
        BusinessOptions business,
        DelegationAccess delegation,
        IGuidGenerator ids,
        IScopedRoleRepository scoped,
        IManifestRepository manifests,
        AdministratorGuard guard,
        ICurrentUser actor,
        RoleManager roles,
        IRoleRepository repository,
        IAdminOperationAccess authorization,
        IdentitySecurityLogManager audit)
    {
        this.business = business;
        this.delegation = delegation;
        this.ids = ids;
        this.scoped = scoped;
        this.manifests = manifests;
        this.guard = guard;
        this.actor = actor;
        this.roles = roles;
        this.repository = repository;
        this.authorization = authorization;
        this.audit = audit;
    }

    public virtual async Task<List<RoleDetailDto>> GetAssignableAsync(int? page, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var scope = await delegation.CurrentAsync(ct);
        var rows = await repository.ListAsync(PageLimits.Catalog(page), ct, scope?.AssignableRoleIds,
            businessOnly: scope != null);
        return rows.Select(r => new RoleDetailDto(r.Id, r.Name)).ToList();
    }

    public virtual async Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        if (await delegation.CurrentAsync(ct) is { } scope) await delegation.RequireAsync(scope.RoleIds.Contains(id));
        return new RoleDetailDto(id, await scoped.RoleNameAsync(id, ct));
    }

    private async Task<List<RowPolicy>> VisiblePoliciesAsync(RoleFeatures state, AdminDelegation? boundary, CancellationToken ct)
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

    private async Task<RoleFeatures> FeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        var name = await scoped.RoleNameAsync(id, ct);
        return await repository.FeaturesAsync(id, application, ct) ?? new RoleFeatures(id, name, application);
    }

    public virtual async Task<RoleFeaturesDto> GetFeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        var state = await FeaturesAsync(id, application, ct);
        var active = await manifests.CurrentAsync(application, ct);
        var modules = active.Select(x => x.Effective()).ToArray();
        var available = modules.SelectMany(m => m.GetProperty("features").EnumerateArray())
            .ToDictionary(f => f.GetProperty("code").GetString()!, f => f.GetProperty("name").GetString()!);
        var apis = modules.SelectMany(m => m.GetProperty("apis").EnumerateArray())
            .Where(api => api.GetProperty("mode").GetString() == "feature")
            .Select(api =>
            {
                var code = api.GetProperty("code").GetString()!;
                var permissions = application == "IAM" && code == "IAM.User.AssignRoles"
                    ? OperationPermissionAttribute.Find<IUserAppService>(nameof(IUserAppService.AssignRolesAsync))!.Permissions.ToArray()
                    : application == "IAM" && code is "IAM.User.List" or "IAM.User.Get" or "IAM.User.Update"
                        ? new[] { Nexus.Iam.Permissions.IamPermissions.Users } : Array.Empty<string>();
                return new FeatureApiDto(code, api.GetProperty("name").GetString()!,
                    api.GetProperty("enabled").GetBoolean() &&
                    api.GetProperty("subjects").EnumerateArray().Any(s => s.GetString() == "user"),
                    api.GetProperty("linkedFeatures"), api.TryGetProperty("requiredFeatures", out var rule) ? rule : null,
                    permissions);
            }).ToArray();
        var contributions = RoleFeatures.Contributions(active);
        var settings = state.ReadScopes();
        var options = RoleFeatures.ReadOptions(active);
        var writeOptions = RoleFeatures.WriteOptions(active);
        var writes = writeOptions.Where(key => settings.GetValueOrDefault(key + "/write") == "write").ToArray();
        var reads = settings.Where(pair => options.ContainsKey(pair.Key)).ToDictionary();
        var scopes = settings.Where(pair => contributions.ContainsKey(pair.Key)).ToDictionary();
        var policies = await VisiblePoliciesAsync(state, boundary, ct);
        return new RoleFeaturesDto(state.Revision(active, policies), state.Features.Where(available.ContainsKey).ToArray(),
            available, apis, scopes, contributions, state.MachineSubjects ?? [], reads, options,
            policies.Select(p => new RowPolicyDto(p.Name, p.Version, p.Read())).ToArray(), writes, writeOptions,
            business.Available(active));
    }

    public virtual async Task<PermissionOptionsDto> GetOptionsAsync(Guid id, string application, PermissionOptionInput input,
        CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        await VisiblePoliciesAsync(await FeaturesAsync(id, application, ct), boundary, ct);
        return await business.SearchAsync(await manifests.CurrentAsync(application, ct), boundary, input, ct);
    }

    public virtual async Task UpdateFeaturesAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await guard.LockAsync(ct);
        if (!await manifests.LockApplicationAsync(application, ct)) throw new BusinessException(IamErrorCodes.Missing);
        var boundary = await delegation.ApplicationAsync(application, ct);
        await delegation.RequireAsync(boundary == null || boundary.RoleIds.Contains(id));
        var state = await FeaturesAsync(id, application, ct);
        static string Describe(RoleFeatures role) => string.Join(", ", role.Features
            .Concat((role.MachineSubjects ?? []).Select(kind => $"subject={kind}")).Concat(
            role.ReadScopes().OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        var before = Describe(state);
        var policies = await VisiblePoliciesAsync(state, boundary, ct);
        RowPolicy? policy = null;
        if (input.Policy is { } edit)
        {
            policy = policies.SingleOrDefault(p => p.Name == edit.Name);
            await delegation.RequireAsync(policy != null || boundary == null);
            if (policy == null)
            {
                policy = new RowPolicy(ids.Create(), application, edit.Name);
                policies.Add(policy);
            }
            if (!input.Scopes.ContainsValue(policy.Scope)) throw new BusinessException(IamErrorCodes.InvalidRequest);
        }
        if (boundary != null)
            await delegation.RequireAsync(WithinPolicies(input.Scopes.Values, policies) && input.MachineSubjects.Length == 0 &&
                state.MachineSubjects is not { Length: > 0 });
        var active = await manifests.CurrentAsync(application, ct);
        if (input.Features != null && state.MayExpand(input.Features, input.Scopes, input.Reads, input.Writes))
            await delegation.RequireAsync(!(await delegation.BeneficiaryRolesAsync(ct)).Contains(id));
        if (policy is { Version: > 0 })
            await delegation.RequirePolicyEditAsync(policy, boundary, ct);
        state.Replace(active, input.Revision, input.Features, input.Scopes,
            input.MachineSubjects, input.Reads, policies, input.Writes);
        policy?.Replace(input.Policy!.Version, input.Policy.Condition);
        await business.ValidateAsync(active, boundary, input.Scopes, policies, ct);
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
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = application, Action = "RoleFeaturesChanged",
            ExtraProperties = { ["TargetId"] = id, ["Role"] = state.RoleName,
                ["Before"] = before, ["After"] = Describe(state) }
        });
    }

    public virtual async Task<List<RoleSummaryDto>> GetListAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Catalog(page);
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        return await ListAsync(number, ct);
    }

    public virtual async Task<string[]> GetPermissionsAsync(int? page, CancellationToken ct)
    {
        var number = PageLimits.Catalog(page);
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        if (await delegation.CurrentAsync(ct) is { } scope)
            return scope.Applications.Order().Select(a => a + ApplicationGrants.AccessSuffix)
                .Skip((number - 1) * PageLimits.CatalogPageSize).Take(PageLimits.CatalogPageSize).ToArray();
        return await AvailableAsync(number, ct);
    }

    public virtual async Task CreateAsync(CreateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        input.Validate();
        await SaveAsync(null, input.Name, input.Permissions, false, ct);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await guard.LockAsync(ct);
        var previous = await repository.PermissionsAsync(id, ct);
        if (await delegation.CurrentAsync(ct) is { } scope)
        {
            await delegation.RequireAsync(scope.RoleIds.Contains(id));
            var allowed = scope.Applications.Select(a => a + ApplicationGrants.AccessSuffix).ToHashSet();
            await delegation.RequireAsync(input.Permissions != null && !previous.Concat(input.Permissions).Except(allowed).Any());
        }
        if (input.Permissions != null && input.Permissions.Except(previous).Any())
            await delegation.RequireAsync(!(await delegation.BeneficiaryRolesAsync(ct)).Contains(id));
        await SaveAsync(id, null, input.Permissions, false, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await delegation.RequireUnrestrictedAsync(ct);
        await SaveAsync(id, null, null, true, ct);
    }

    private async Task SaveAsync(Guid? id, string? name, string[]? permissions, bool delete, CancellationToken ct)
    {
        var change = await roles.SaveAsync(actor.GetId(), id, name, permissions, delete, ct);
        change.Result.ThrowIfFailed(InvalidRole, DuplicateRole, ProtectedRole);
        await audit.SaveAsync(new AdminSecurityLogContext
        {
            ClientId = "IAM", Action = change.Action,
            ExtraProperties = { ["RoleId"] = change.Id, ["Role"] = change.Name,
                ["Before"] = change.Before, ["After"] = change.After }
        });
    }

    private async Task<string[]> AvailableAsync(int page, CancellationToken ct)
    {
        var features = ApplicationGrants.Features;
        var offset = (page - 1) * PageLimits.CatalogPageSize;
        var prefix = features.Skip(offset).Take(PageLimits.CatalogPageSize).ToArray();
        var access = await repository.AccessNamesAsync(Math.Max(0, offset - features.Count), PageLimits.CatalogPageSize - prefix.Length, ct);
        return [.. prefix, .. access];
    }

    private async Task<List<RoleSummaryDto>> ListAsync(int page, CancellationToken ct)
    {
        var scope = await delegation.CurrentAsync(ct);
        return (await repository.ListAsync(page, ct, scope?.RoleIds))
            .Select(r => new RoleSummaryDto(r.Id, r.Name, scope == null ? r.Permissions : r.Permissions.Where(p =>
                scope.Applications.Contains(p.Split('.')[0])).ToArray())).ToList();
    }
}
