using Nexus.Application.Contracts.Authorization;
using System.Text.Json;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Users;

namespace Nexus.Iam.Authorization;

public sealed class BusinessOptions : ITransientDependency
{
    private readonly IPermissionOptionProvider[] providers;
    private readonly ICurrentTenant tenant;
    private readonly ICurrentUser actor;

    public BusinessOptions(IEnumerable<IPermissionOptionProvider> providers, ICurrentTenant tenant, ICurrentUser actor)
    {
        this.providers = providers.ToArray();
        this.tenant = tenant;
        this.actor = actor;
    }

    public Dictionary<string, string[]> Available(IEnumerable<PermissionManifest> manifests) =>
        Catalog(manifests).GroupBy(entry => entry.Key.Scope)
            .ToDictionary(group => group.Key, group => group.Select(entry => entry.Key.Field).ToArray());

    public async Task<PermissionOptionsDto> SearchAsync(IEnumerable<PermissionManifest> manifests,
        AdminDelegation? boundary, PermissionOptionInput input, CancellationToken ct)
    {
        if (!Catalog(manifests).TryGetValue((input.Scope, input.Field), out var provider) || provider == null)
            throw Invalid();
        return await provider.SearchAsync(tenant.Id, actor.GetId(), boundary?.OrganizationIds, input, ct);
    }

    public async Task ValidateAsync(IEnumerable<PermissionManifest> manifests, AdminDelegation? boundary,
        Dictionary<string, string> scopes, IEnumerable<RowPolicy> policies, CancellationToken ct)
    {
        var referenced = scopes.ToLookup(pair => pair.Value, pair => pair.Key);
        var catalog = Catalog(manifests);
        var checkedOptions = new HashSet<(IPermissionOptionProvider, string, Guid)>();
        foreach (var policy in policies.Where(p => referenced.Contains(p.Scope)))
        {
            var rule = new RowCondition(policy.Read());
            foreach (var scope in referenced[policy.Scope])
            {
                if (rule.RequiresMembership && !catalog.ContainsKey((scope, "projectMember"))) throw Invalid();
                foreach (var (field, code) in rule.References)
                {
                    if (!catalog.TryGetValue((scope, field), out var provider) || provider == null) throw Invalid();
                    if (checkedOptions.Add((provider, field, code)) &&
                        !await provider.CanAssignAsync(tenant.Id, actor.GetId(), boundary?.OrganizationIds, field, code, ct))
                        throw Invalid();
                }
            }
        }
    }

    // A shared policy may have been changed through another role since its original assignment.
    // Check the current use and provider rather than relying on the authority of that editor.
    internal async Task<bool> IsCurrentAsync(PermissionManifest manifest, JsonElement api, List<RoleScope> sources,
        Dictionary<string, RowCondition> policies, CancellationToken ct)
    {
        if (!policies.Values.Any(p => p.RequiresMembership || p.References.Any())) return true;
        var catalog = Catalog([manifest]);
        var checkedOptions = new HashSet<(IPermissionOptionProvider, string, Guid)>();
        var operation = api.GetProperty("operation").GetString()!;
        foreach (var use in api.GetProperty("uses").EnumerateArray())
        {
            if (!use.TryGetProperty("contributingFeatures", out var features)) continue;
            foreach (var item in features.EnumerateArray())
            {
                var feature = item.GetString()!;
                var key = RoleFeatures.ScopeKey(feature, operation, use);
                foreach (var source in sources)
                {
                    if (source.Range(manifest.Application + ":" + feature, key) is not { } name ||
                        !policies.TryGetValue(name, out var rule)) continue;
                    if (rule.RequiresMembership && !catalog.ContainsKey((key, "projectMember"))) return false;
                    foreach (var (field, code) in rule.References)
                    {
                        if (!catalog.TryGetValue((key, field), out var provider) || provider == null) return false;
                        if (checkedOptions.Add((provider, field, code)) &&
                            !await provider.IsActiveAsync(tenant.Id, field, code, ct)) return false;
                    }
                }
            }
        }
        return true;
    }

    private Dictionary<(string Scope, string Field), IPermissionOptionProvider?> Catalog(
        IEnumerable<PermissionManifest> manifests)
    {
        var result = new Dictionary<(string, string), IPermissionOptionProvider?>();
        foreach (var manifest in manifests)
        {
            var module = manifest.Effective();
            var resources = module.GetProperty("resources").EnumerateArray()
                .ToDictionary(r => r.GetProperty("code").GetString()!);
            foreach (var api in module.GetProperty("apis").EnumerateArray())
            foreach (var use in api.GetProperty("uses").EnumerateArray())
            {
                if (!use.TryGetProperty("contributingFeatures", out var features) ||
                    use.GetProperty("action").GetString() is not ("Read" or "Export")) continue;
                var resource = use.GetProperty("resource").GetString()!;
                var definition = resources[resource];
                if (definition.GetProperty("classification").GetString() != "controlled") continue;
                foreach (var feature in features.EnumerateArray())
                {
                    var key = RoleFeatures.ScopeKey(feature.GetString()!, api.GetProperty("operation").GetString()!, use);
                    if (MemberDeclared(definition)) result.Add((key, "projectMember"), null);
                    foreach (var field in definition.GetProperty("fields").EnumerateArray())
                    {
                        var name = field.GetProperty("code").GetString()!;
                        if (name is not ("projectId" or "organizationId") || field.GetProperty("type").GetString() != "id"
                            || !field.TryGetProperty("provider", out var provider)) continue;
                        var matches = providers.Where(p => p.Matches(manifest.Application, manifest.Module, resource,
                            name, provider.GetString()!)).Take(2).ToArray();
                        if (matches.Length == 1) result.Add((key, name), matches[0]);
                    }
                }
            }
        }
        return result;
    }

    internal static bool MemberDeclared(JsonElement definition) =>
        definition.TryGetProperty("relations", out var relations) &&
        relations.EnumerateArray().Any(r => r.GetString() == "projectMember");

    private static BusinessException Invalid() => new BusinessException(IamErrorCodes.InvalidRequest);
}
