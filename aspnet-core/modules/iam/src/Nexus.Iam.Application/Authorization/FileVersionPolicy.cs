using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class FileVersionPolicy : IFileVersionPolicy, ITransientDependency
{
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IScopedRoleRepository scoped;
    private readonly IdentitySecurityLogManager audit;
    private static readonly JsonElement contract = Contract();

    public FileVersionPolicy(IManifestRepository manifests, IRoleRepository roles, IScopedRoleRepository scoped,
        IdentitySecurityLogManager audit)
    {
        this.manifests = manifests;
        this.roles = roles;
        this.scoped = scoped;
        this.audit = audit;
    }

    // The published, versioned resource and operation mapping is the executor's capability ceiling.
    private static JsonElement Contract()
    {
        using var stream = typeof(FileVersionPolicy).Assembly.GetManifestResourceStream("File.VersionGrants")!;
        var document = JsonNode.Parse(stream)!;
        foreach (var api in document["apis"]!.AsArray()) api!["enabled"] = true;
        return JsonSerializer.SerializeToElement(document);
    }

    private static bool Approved(JsonElement module, string operation, out JsonElement entry)
    {
        entry = module.GetProperty("apis").EnumerateArray().SingleOrDefault(a =>
            a.GetProperty("code").GetString() == operation);
        var actual = entry;
        return entry.ValueKind == JsonValueKind.Object &&
            JsonElement.DeepEquals(contract.GetProperty("resources"), module.GetProperty("resources")) &&
            contract.GetProperty("apis").EnumerateArray().Any(a => JsonElement.DeepEquals(a, actual));
    }

    public async Task<(string Snapshot, JsonElement[] Assignments)?> EvaluateAsync(Guid actor, string operation,
        string revision, string decisionId, string executor, CancellationToken ct)
    {
        var active = await manifests.CurrentAsync("File", ct);
        if (PermissionManifest.CatalogRevision(active) != revision)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var rows = new List<JsonElement>();
        if (active.SingleOrDefault(m => m.Module == "VersionGrants")?.Effective() is { } module &&
            Approved(module, operation, out var entry) && operation is "File.Eligibility.Qa" or "File.Eligibility.Preview" &&
            await roles.IsActiveAsync(actor, ct) &&
            (await roles.MandatoryAsync("File", "VersionGrants", ct)).Count == 0)
        {
            var grants = await scoped.SourcesAsync(actor, ct);
            var admission = RoleScope.Resolve(grants, "File.Access", "", "", "");
            var feature = entry.GetProperty("linkedFeatures").GetString()!;
            var use = entry.GetProperty("uses")[0];
            var key = RoleFeatures.ScopeKey(feature, operation, use);
            foreach (var grant in grants.Where(g => g.Feature == "File:" + feature))
            {
                if (!admission.Contains(null) && !admission.Contains(grant.Organization)) continue;
                if (grant.RoleId is not Guid roleId || grant.Origin is not ("global" or "assignment" or "position") ||
                    (grant.Origin == "global") != (grant.Organization == null)) return await FinishAsync(false);
                var range = grant.Range(grant.Feature, key);
                if (range == null || range == "organization" && grant.Organization == null) continue;
                if (range is not ("all" or "organization")) return await FinishAsync(false);
                rows.Add(JsonSerializer.SerializeToElement(new
                {
                    source = grant.Origin, sourceId = $"{decisionId}-{rows.Count}", roleId,
                    organizationId = grant.Organization, feature, resource = "VersionGrant",
                    action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
                    boundary = grant.Organization == null ? "global" : "organization",
                    mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
                }));
            }
        }
        return await FinishAsync(rows.Count > 0);

        async Task<(string Snapshot, JsonElement[] Assignments)?> FinishAsync(bool allowed)
        {
            var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                actor, executor, revision, operation, rows
            })));
            await audit.SaveAsync(new AdminSecurityLogContext(denied: !allowed)
            {
                Action = allowed ? "ApiAllowed" : "ApiDenied", ClientId = "File", UserName = actor.ToString("D"),
                ExtraProperties = { ["TargetId"] = operation, ["After"] = $"service {executor} {decisionId} {revision} {snapshot}" }
            });
            return allowed ? (snapshot, rows.ToArray()) : null;
        }
    }
}
