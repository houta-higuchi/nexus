using System.Security.Cryptography;
using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Machines;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class DelegationPolicy : IDelegationPolicy, ITransientDependency
{
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IScopedRoleRepository scoped;
    private readonly MachineManager machines;
    private readonly IdentitySecurityLogManager audit;

    public DelegationPolicy(IManifestRepository manifests, IRoleRepository roles, IScopedRoleRepository scoped,
        MachineManager machines, IdentitySecurityLogManager audit)
    {
        this.audit = audit;
        this.manifests = manifests;
        this.roles = roles;
        this.scoped = scoped;
        this.machines = machines;
    }

    public async Task<(string Snapshot, JsonElement Plan)?> EvaluateAsync(Guid actor, Guid machine, string clientId,
        string source, string sourceApi, string sourceOperation, string sourceRevision, string application,
        string api, string operation, string revision, string resource, string purpose, Guid record,
        string chainId, string decisionId, string executor, CancellationToken ct)
    {
        var (_, _, origin) = await EntryAsync(source, sourceApi, sourceRevision, ct);
        var (moduleName, module, entry) = await EntryAsync(application, api, revision, ct);
        // Fingerprint the versions actually consulted, including on an early denial.
        List<RoleScope> grants = [];
        (MachineIdentity Identity, List<RoleFeatures> Roles)? service = null;
        MandatoryPolicy? mandatory = null;
        if (!await roles.IsActiveAsync(actor, ct)) return await RecordAsync("Inactive");
        grants = await scoped.SourcesAsync(actor, ct);
        var features = RoleScope.Features(grants, null)
            .Where(p => p.Key.StartsWith(source + ":", StringComparison.Ordinal) && p.Value.Contains(null))
            .Select(p => p.Key[(source.Length + 1)..]).ToHashSet(StringComparer.Ordinal);
        if (!FeatureRule.Allows(origin, sourceOperation, features) || origin.GetProperty("uses").GetArrayLength() != 0)
            return await RecordAsync("SourceFeature");

        service = await machines.ResolveAsync(clientId, application, ct);
        if (service is not { } caller ||
            caller.Identity.Id != machine || caller.Identity.Application != source || caller.Identity.Kind != "service")
            return await RecordAsync("Caller");

        // Only a single contributing feature and a single controlled read are supported here.
        if (entry.ValueKind != JsonValueKind.Object || !entry.GetProperty("enabled").GetBoolean() ||
            entry.GetProperty("operation").GetString() != operation || entry.GetProperty("mode").GetString() != "delegated" ||
            !entry.GetProperty("subjects").EnumerateArray().Select(x => x.GetString()).ToHashSet().SetEquals(["user", "service"]) ||
            entry.TryGetProperty("requiredFeatures", out _) || !entry.TryGetProperty("linkedFeatures", out var linked) ||
            linked.ValueKind != JsonValueKind.String || entry.GetProperty("uses").GetArrayLength() != 1)
            return await RecordAsync("TargetEntry");
        var feature = linked.GetString()!;
        var use = entry.GetProperty("uses")[0];
        if (use.GetProperty("resource").GetString() != resource || use.GetProperty("action").GetString() != "Read" ||
            use.GetProperty("purpose").GetString() != purpose ||
            !use.TryGetProperty("contributingFeatures", out var contributors) || contributors.GetArrayLength() != 1 ||
            contributors[0].GetString() != feature) return await RecordAsync("TargetUse");
        var model = module.GetProperty("resources").EnumerateArray().Single(r => r.GetProperty("code").GetString() == resource);
        if (model.GetProperty("classification").GetString() != "controlled" || model.TryGetProperty("mandatory", out _) ||
            !HasIdentifier(model, "id") || !HasIdentifier(model, "owner")) return await RecordAsync("Resource");
        // The single-record adapter cannot enforce a company or clearance condition.
        mandatory = (await roles.MandatoryAsync(application, moduleName, ct)).FirstOrDefault(rule => rule.Resource == resource);
        if (mandatory != null)
            return await RecordAsync("MandatoryPolicy");
        var fields = RoleFeatures.Fields(module, use).ToArray();
        if (fields.Length != 1 || fields[0].Classification != "ordinary" || fields[0].Ceiling != "plain")
            return await RecordAsync("Field");
        var key = RoleFeatures.ScopeKey(feature, operation, use);
        if (!caller.Roles.Any(r => r.Features.Contains(feature) && r.ReadScopes().GetValueOrDefault(key) == "all"))
            return await RecordAsync("ServiceGrant");

        // Delegation substitutes only for target UI admission. The user's resource grant is independent.
        var ranges = grants.Where(g => g.Organization == null).Select(g => g.Range(application + ":" + feature, key))
            .ToHashSet();
        if (!ranges.Contains("all") && !ranges.Contains("self")) return await RecordAsync("UserScope");
        var plan = DelegatedRead.Plan(resource, purpose, fields[0].Code, record, actor, !ranges.Contains("all"));
        var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            source, sourceApi, sourceOperation, sourceRevision, application, api, operation, revision, actor,
            machine, clientId, caller.Identity.Version, plan,
            roles = caller.Roles.OrderBy(r => r.RoleId).Select(r => new { r.RoleId, r.Version })
        })));
        return await RecordAsync("Allowed", (snapshot, plan));

        async Task<(string Snapshot, JsonElement Plan)?> RecordAsync(string result,
            (string Snapshot, JsonElement Plan)? allowed = null)
        {
            var authorizationVersion = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                source, sourceRevision, application, revision, actor, machine,
                userGrants = grants.Where(g => g.Organization == null)
                    .Select(g => new { g.Feature, g.RoleId, g.RoleVersion }).Distinct()
                    .OrderBy(g => g.Feature, StringComparer.Ordinal).ThenBy(g => g.RoleId),
                machineVersion = service?.Identity.Version,
                machineGrants = service?.Roles.OrderBy(r => r.RoleId).Select(r => new { r.RoleId, r.Version }),
                mandatoryVersion = mandatory?.Version
            })));
            await audit.SaveAsync(new AdminSecurityLogContext(denied: allowed == null)
            {
                Action = allowed == null ? "DelegatedCallDenied" : "DelegatedCallAllowed",
                UserName = actor.ToString("D"), ClientId = application,
                ExtraProperties =
                {
                    ["TargetId"] = api,
                    ["After"] = JsonSerializer.Serialize(new
                    {
                        chainId, decisionId, executor, machine, clientId, source, sourceApi, sourceOperation,
                        sourceRevision, application, api, operation, revision, resource, purpose, result,
                        authorizationVersion, snapshot = allowed?.Snapshot
                    })
                }
            });
            return allowed;
        }
    }

    private static bool HasIdentifier(JsonElement model, string name) =>
        model.GetProperty("fields").EnumerateArray().Any(f =>
            f.GetProperty("code").GetString() == name && f.GetProperty("type").GetString() == "id");

    private async Task<(string Name, JsonElement Module, JsonElement Entry)> EntryAsync(string application, string api,
        string revision, CancellationToken ct)
    {
        var active = await manifests.CurrentAsync(application, ct);
        if (PermissionManifest.CatalogRevision(active) != revision)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        return active.Select(m => (m.Module, Body: m.Effective()))
            .SelectMany(m => m.Body.GetProperty("apis").EnumerateArray().Select(e => (m.Module, m.Body, e)))
            .SingleOrDefault(x => x.e.GetProperty("code").GetString() == api &&
                x.e.TryGetProperty("entryKind", out var kind) && kind.GetString() == "internal");
    }
}
