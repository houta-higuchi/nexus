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

    public virtual async Task<RoleDetailDto> GetAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        return new RoleDetailDto(id, await scoped.RoleNameAsync(id, ct));
    }

    private async Task<RoleFeatures> FeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        var name = await scoped.RoleNameAsync(id, ct);
        return await repository.FeaturesAsync(id, application, ct) ?? new RoleFeatures(id, name, application);
    }

    public virtual async Task<RoleFeaturesDto> GetFeaturesAsync(Guid id, string application, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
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
                    : Array.Empty<string>();
                return new FeatureApiDto(code, api.GetProperty("name").GetString()!,
                    api.GetProperty("enabled").GetBoolean() &&
                    api.GetProperty("subjects").EnumerateArray().Any(s => s.GetString() == "user"),
                    api.GetProperty("linkedFeatures"), api.TryGetProperty("requiredFeatures", out var rule) ? rule : null,
                    permissions);
            }).ToArray();
        var contributions = RoleFeatures.Contributions(active);
        var settings = state.ReadScopes();
        var options = RoleFeatures.ReadOptions(active);
        var reads = settings.Where(pair => options.ContainsKey(pair.Key)).ToDictionary();
        var scopes = settings.Where(pair => contributions.ContainsKey(pair.Key)).ToDictionary();
        var policies = await repository.PoliciesAsync(application, ct);
        return new RoleFeaturesDto(state.Revision(active, policies), state.Features.Where(available.ContainsKey).ToArray(),
            available, apis, scopes, contributions, state.MachineSubjects ?? [], reads, options,
            policies.Select(p => new RowPolicyDto(p.Name, p.Version, p.Read())).ToArray());
    }

    public virtual async Task UpdateFeaturesAsync(Guid id, string application, UpdateFeaturesInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await guard.LockAsync(ct);
        if (!await manifests.LockApplicationAsync(application, ct)) throw new BusinessException(IamErrorCodes.Missing);
        var state = await FeaturesAsync(id, application, ct);
        static string Describe(RoleFeatures role) => string.Join(", ", role.Features
            .Concat((role.MachineSubjects ?? []).Select(kind => $"subject={kind}")).Concat(
            role.ReadScopes().OrderBy(p => p.Key).Select(p => $"{p.Key}={p.Value}")));
        var before = Describe(state);
        var policies = await repository.PoliciesAsync(application, ct);
        RowPolicy? policy = null;
        if (input.Policy is { } edit)
        {
            policy = policies.SingleOrDefault(p => p.Name == edit.Name);
            if (policy == null)
            {
                policy = new RowPolicy(ids.Create(), application, edit.Name);
                policies.Add(policy);
            }
            if (!input.Scopes.ContainsValue(policy.Scope)) throw new BusinessException(IamErrorCodes.InvalidRequest);
        }
        state.Replace(await manifests.CurrentAsync(application, ct), input.Revision, input.Features, input.Scopes,
            input.MachineSubjects, input.Reads, policies);
        if (policy != null)
        {
            policy.Replace(input.Policy!.Version, input.Policy.Condition);
            if (policy.Version == 1) await repository.AddAsync(policy);
            await audit.SaveAsync(new AdminSecurityLogContext
            {
                ClientId = application, Action = "DataPolicyChanged",
                ExtraProperties = { ["TargetId"] = policy.Id, ["Before"] = input.Policy.Version.ToString(),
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
        return await AvailableAsync(number, ct);
    }

    public virtual async Task CreateAsync(CreateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        input.Validate();
        await SaveAsync(null, input.Name, input.Permissions, false, ct);
    }

    public virtual async Task UpdateAsync(Guid id, UpdateRoleInput input, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
        await SaveAsync(id, null, input.Permissions, false, ct);
    }

    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await authorization.RequireOperationAsync<IRoleAppService>(ct);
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
        return (await repository.ListAsync(page, ct))
            .Select(r => new RoleSummaryDto(r.Id, r.Name, r.Permissions)).ToList();
    }
}
