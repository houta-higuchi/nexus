using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Machines;
using Nexus.Iam.Roles;
using Nexus.Iam.Users;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class FileVersionPolicy : IFileVersionPolicy, ITransientDependency
{
    private readonly IFileQaDelegationPolicy delegation;
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IScopedRoleRepository scoped;
    private readonly IdentitySecurityLogManager audit;
    private readonly MachineManager machines;
    private readonly IDelegationRepository delegations;
    private readonly IConfiguration settings;
    private readonly IMachineRepository identities;
    private static readonly JsonElement contract = Contract("File.VersionGrants");
    private static readonly JsonElement selection = Contract("File.Selection");
    private static readonly JsonElement sources = Contract("File.FileGrants");
    private static readonly JsonElement indexReads = Contract("File.Read");

    public FileVersionPolicy(IFileQaDelegationPolicy delegation, IManifestRepository manifests, IRoleRepository roles, IScopedRoleRepository scoped,
        IdentitySecurityLogManager audit, MachineManager machines, IDelegationRepository delegations, IConfiguration settings,
        IMachineRepository identities)
    {
        this.delegation = delegation;
        this.manifests = manifests;
        this.roles = roles;
        this.scoped = scoped;
        this.audit = audit;
        this.delegations = delegations;
        this.settings = settings;
        this.machines = machines;
        this.identities = identities;
    }

    // The published, versioned resource and operation mapping is the executor's capability ceiling.
    private static JsonElement Contract(string resource)
    {
        using var stream = typeof(FileVersionPolicy).Assembly.GetManifestResourceStream(resource)!;
        var document = JsonNode.Parse(stream)!;
        foreach (var api in document["apis"]!.AsArray()) api!["enabled"] = true;
        return JsonSerializer.SerializeToElement(document);
    }

    private static bool IsSelection(string operation) =>
        operation is "File.Qa.Current" or "File.Qa.Versions" or "File.Qa.Launch";

    private static bool IsManagement(string operation) =>
        sources.GetProperty("apis").EnumerateArray().Any(a => a.GetProperty("code").GetString() == operation);

    private static bool Approved(JsonElement module, string operation, out JsonElement entry)
    {
        entry = module.GetProperty("apis").EnumerateArray().SingleOrDefault(a =>
            a.GetProperty("code").GetString() == operation);
        var actual = entry;
        var contract = IsSelection(operation) ? selection : IsIndexRead(operation) ? indexReads : IsManagement(operation) ? sources : FileVersionPolicy.contract;
        return entry.ValueKind == JsonValueKind.Object &&
            JsonElement.DeepEquals(contract.GetProperty("resources"), module.GetProperty("resources")) &&
            contract.GetProperty("apis").EnumerateArray().Any(a => JsonElement.DeepEquals(a, actual));
    }

    private async Task<bool> TargetAsync(JsonElement target, JsonElement module, List<RoleScope> grants,
        string? clientId, CancellationToken ct)
    {
        var role = target.GetProperty("roleId").GetGuid();
        var organization = target.GetProperty("organizationId").Deserialize<Guid?>();
        var purpose = target.GetProperty("purpose").GetString();
        if (role == Guid.Empty || organization == Guid.Empty || grants.Any(g => g.RoleId == role) ||
            target.GetProperty("scope").GetString() != (organization.HasValue ? "organization" : "global") ||
            organization.HasValue && !(await scoped.HierarchyAsync(ct)).Any(o => o.Id == organization) ||
            await roles.FeaturesAsync(role, "File", ct) is not { } state ||
            state.RoleName == AdministratorGuard.Role || !await roles.AllExistAsync([state.RoleName], ct))
            return false;
        var operation = purpose switch
        {
            "index" => "File.Eligibility.Index",
            "qa" => "File.Eligibility.Qa",
            "preview" => "File.Eligibility.Preview",
            "download" => "File.Eligibility.Download",
            _ => null
        };
        if (operation == null || !Approved(module, operation, out var entry)) return false;
        var feature = entry.GetProperty("linkedFeatures").GetString()!;
        var key = RoleFeatures.ScopeKey(feature, operation, entry.GetProperty("uses")[0]);
        if (purpose == "index")
            return organization == null && clientId != null &&
                await machines.ResolveAsync(clientId, "File", ct) is { } actor &&
                actor.Identity.Kind == "service" && actor.Identity.Enabled &&
                actor.Roles.Any(r => r.RoleId == role && IndexRole(r, key)) &&
                await identities.IsDedicatedAsync(role, actor.Identity.Id, ct);
        return state.Features.Contains(feature) && state.MachineSubjects is not { Length: > 0 } &&
            state.ReadScopes().GetValueOrDefault(key) is { } range &&
            (range == "all" || organization.HasValue && range == "organization");
    }

    private static bool IsIndexRead(string operation) =>
        operation is "FileRead.IndexMetadata" or "FileRead.IndexContent";

    private static bool IndexRole(RoleFeatures role, string key) =>
        role.Features.Contains("VersionIndex") &&
        role.Features.All(code => code is "VersionIndex" or "IndexMetadata" or "IndexContent" or "IndexRevision" or "IndexMembers") &&
        role.MachineSubjects is ["service"] &&
        role.ReadScopes().GetValueOrDefault(key) == "all";

    private static bool Allows(RoleScope grant, JsonElement entry, out bool unsupported)
    {
        unsupported = false;
        var operation = entry.GetProperty("operation").GetString()!;
        var feature = entry.GetProperty("linkedFeatures").GetString()!;
        var use = entry.GetProperty("uses")[0];
        var key = RoleFeatures.ScopeKey(feature, operation, use);
        var range = grant.Range("File:" + feature, key);
        if (range == null || range == "organization" && grant.Organization == null) return false;
        unsupported = range is not ("all" or "organization");
        if (IsManagement(operation) || IsSelection(operation))
            return !unsupported && use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
            {
                var fieldKey = RoleFeatures.FieldKey(key, field.Name);
                return (field.Value.GetProperty("read").GetString() == "hidden" ||
                        grant.Range(grant.Feature, fieldKey) == "plain") &&
                    field.Value.GetProperty("permissions").EnumerateArray().All(p =>
                        grant.Range(grant.Feature, fieldKey + "/" + p.GetString()) == p.GetString());
            });
        return !unsupported && (operation != "File.VersionGrant.List" ||
            use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
                grant.Range(grant.Feature, RoleFeatures.FieldKey(key, field.Name)) == "plain"));
    }

    public async Task<(string Snapshot, JsonElement[] Assignments, JsonElement[] Inspected)?> EvaluateAsync(Guid actor, string operation,
        string revision, string decisionId, string executor, bool gateway, JsonElement? target, string? clientId, CancellationToken ct,
        bool site = false, JsonElement? inspect = null)
    {
        var active = await manifests.CurrentAsync("File", ct);
        if (PermissionManifest.CatalogRevision(active) != revision)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var rows = new List<JsonElement>();
        var inspected = new List<JsonElement>();
        var stage = gateway ? "gateway" : "service";
        var read = IsIndexRead(operation);
        var index = read || operation == "File.Eligibility.Index";
        var management = IsManagement(operation);
        var moduleName = IsSelection(operation) ? "FileSelection" : read ? "FileRead" : management ? "FileGrants" : "VersionGrants";
        if ((management || IsSelection(operation)) && !gateway && !site ||
            IsSelection(operation) && active.SingleOrDefault(m => m.Module == "FileCutover")?.ModuleVersion != "2.0.0" ||
            active.SingleOrDefault(m => m.Module == moduleName)?.Effective() is not { } module ||
            !Approved(module, operation, out var entry) ||
            (await roles.MandatoryAsync("File", moduleName, ct)).Count != 0)
            return await FinishAsync(false);
        var feature = entry.GetProperty("linkedFeatures").GetString()!;
        var use = entry.GetProperty("uses")[0];
        if (index)
        {
            if (active.SingleOrDefault(m => m.Module == "FileCutover")?.ModuleVersion != "2.0.0" ||
                clientId == null || await machines.ResolveAsync(clientId, "File", ct) is not { } machine ||
                !machine.Identity.Enabled || machine.Identity.Kind != "service" || machine.Identity.Id != actor ||
                read && machine.Identity.Application != "Assistant")
                return await FinishAsync(false);
            var key = RoleFeatures.ScopeKey(feature, operation, use);
            foreach (var role in machine.Roles.Where(r => IndexRole(r, key) && r.Features.Contains(feature)))
            {
                if (!await identities.IsDedicatedAsync(role.RoleId, actor, ct)) continue;
                var scopes = role.ReadScopes();
                if (!use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
                    scopes.GetValueOrDefault(RoleFeatures.FieldKey(key, field.Name)) == "plain")) continue;
                rows.Add(JsonSerializer.SerializeToElement(new
                {
                    source = "machine", sourceId = $"{decisionId}-{rows.Count}", roleId = role.RoleId,
                    organizationId = (Guid?)null, feature, resource = use.GetProperty("resource"),
                    action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
                    boundary = "global", mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
                }));
            }
            return await FinishAsync(rows.Count > 0);
        }
        if (!await roles.IsActiveAsync(actor, ct)) return await FinishAsync(false);
        var grants = await scoped.SourcesAsync(actor, ct);
        var restricted = management && await delegations.FindAsync(actor, ct) != null;
        if (restricted && operation is "File.VersionGrant.GrantService" or "File.VersionGrant.RevokeService")
            return await FinishAsync(false);
        bool CanInspect(Guid role, Guid? user) => !restricted &&
            settings.GetSection("Authorization:FileQa:Inspectors").GetChildren().Any(b =>
                Guid.TryParse(b["RoleId"], out var configured) && configured == role &&
                b.GetSection("UserIds").GetChildren().Any(item =>
                    Guid.TryParse(item.Value, out var allowed) && allowed != Guid.Empty && (!user.HasValue || allowed == user)));
        if (!Collect(grants, entry, rows, decisionId)) return await FinishAsync(false);
        if (target.HasValue && operation == "File.VersionGrant.GrantService")
        {
            if (!await delegation.IsGrantTargetAsync(target.Value, actor, ct)) return await FinishAsync(false);
        }
        else if (target.HasValue &&
            (active.SingleOrDefault(m => m.Module == "VersionGrants")?.Effective() is not { } versions ||
             !await TargetAsync(target.Value, versions, grants, clientId, ct))) return await FinishAsync(false);
        if (inspect is { } request && rows.Count > 0)
        {
            var user = request.GetProperty("userId").GetGuid();
            var eligibility = request.GetProperty("purpose").GetString() switch
            {
                "qa" => "File.Eligibility.Qa",
                "download" => "File.Eligibility.Download",
                "preview" => "File.Eligibility.Preview",
                _ => throw new InvalidOperationException()
            };
            if (!await roles.IsActiveAsync(user, ct) ||
                active.SingleOrDefault(m => m.Module == "VersionGrants")?.Effective() is not { } fixedModule ||
                !Approved(fixedModule, eligibility, out var eligible) ||
                (await roles.MandatoryAsync("File", "VersionGrants", ct)).Count != 0 ||
                !Collect(await scoped.SourcesAsync(user, ct), eligible, inspected, decisionId + "-subject"))
                return await FinishAsync(false);
        }
        return await FinishAsync(rows.Count > 0);

        bool Collect(List<RoleScope> grants, JsonElement entry, List<JsonElement> rows, string decisionId)
        {
            var operation = entry.GetProperty("operation").GetString()!;
            var feature = entry.GetProperty("linkedFeatures").GetString()!;
            var use = entry.GetProperty("uses")[0];
            var admission = RoleScope.Resolve(grants, "File.Access", "", "", "");
            foreach (var grant in grants.Where(g => g.Feature == "File:" + feature))
            {
                if (!admission.Contains(null) && !admission.Contains(grant.Organization)) continue;
                if (grant.RoleId is not Guid roleId || grant.Origin is not ("global" or "assignment" or "position") ||
                    (grant.Origin == "global") != (grant.Organization == null)) return false;
                if (!Allows(grant, entry, out var unsupported))
                {
                    if (unsupported) return false;
                    continue;
                }
                if (target.HasValue && target.Value.GetProperty("organizationId").Deserialize<Guid?>() != grant.Organization)
                    continue;
                if (operation == "File.VersionGrant.Remaining" &&
                    (grant.Organization.HasValue || !CanInspect(roleId, inspect?.GetProperty("userId").GetGuid()))) continue;
                var row = JsonSerializer.SerializeToNode(new
                {
                    source = grant.Origin, sourceId = $"{decisionId}-{rows.Count}", roleId,
                    organizationId = grant.Organization, feature, resource = use.GetProperty("resource"),
                    action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
                    boundary = grant.Organization == null ? "global" : "organization",
                    mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
                })!;
                if (operation is "File.VersionGrant.List" or "File.VersionGrant.Sources" or "File.Qa.Current" or "File.Qa.Versions")
                {
                    var previews = new JsonArray();
                    foreach (var code in use.GetProperty("previewOperations").EnumerateArray())
                    {
                        if (!Approved(module, code.GetString()!, out var preview)) continue;
                        if ((restricted || grant.Organization.HasValue) &&
                            code.GetString() is "File.VersionGrant.GrantService" or "File.VersionGrant.RevokeService") continue;
                        if (code.GetString() == "File.VersionGrant.Remaining" &&
                            (grant.Organization.HasValue || !CanInspect(roleId, null))) continue;
                        var linked = "File:" + preview.GetProperty("linkedFeatures").GetString();
                        if (grants.Any(g => g.RoleId == roleId && g.Origin == grant.Origin && g.Organization == grant.Organization &&
                            g.Feature == linked && Allows(g, preview, out _))) previews.Add(code.GetString());
                    }
                    row["previewOperations"] = previews;
                }
                rows.Add(JsonSerializer.SerializeToElement(row));
            }
            return true;
        }

        async Task<(string Snapshot, JsonElement[] Assignments, JsonElement[] Inspected)?> FinishAsync(bool allowed)
        {
            var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                actor, executor, revision, operation, rows, target, stage, inspect, inspected
            })));
            await audit.SaveAsync(new AdminSecurityLogContext(denied: !allowed)
            {
                Action = index ? allowed ? "MachineAllowed" : "MachineDenied" : allowed ? "ApiAllowed" : "ApiDenied",
                ClientId = "File", UserName = index ? $"machine:{actor:D}" : actor.ToString("D"),
                ExtraProperties = { ["TargetId"] = operation, ["After"] = $"{stage} {executor} {decisionId} {revision} {snapshot}" + (index ? $" {clientId} index" : "") }
            });
            return allowed ? (snapshot, rows.ToArray(), inspected.ToArray()) : null;
        }
    }
}
