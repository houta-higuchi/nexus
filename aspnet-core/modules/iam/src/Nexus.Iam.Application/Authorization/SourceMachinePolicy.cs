using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Machines;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class SourceMachinePolicy : ISourceMachinePolicy, ITransientDependency
{
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IMachineRepository identities;
    private readonly MachineManager machines;
    private readonly IdentitySecurityLogManager log;

    public SourceMachinePolicy(IManifestRepository manifests, IRoleRepository roles, IMachineRepository identities,
        MachineManager machines, IdentitySecurityLogManager log)
    {
        this.manifests = manifests;
        this.roles = roles;
        this.identities = identities;
        this.machines = machines;
        this.log = log;
    }

    private static JsonElement Approved(string resource, JsonElement module, string operation)
    {
        using var stream = typeof(SourceMachinePolicy).Assembly.GetManifestResourceStream(resource)!;
        var template = JsonNode.Parse(stream)!;
        if (!JsonElement.DeepEquals(module.GetProperty("resources"), JsonSerializer.SerializeToElement(template["resources"])))
            return default;
        var api = template["apis"]!.AsArray().Single(a => a!["code"]!.GetValue<string>() == operation)!;
        api["enabled"] = true;
        return module.GetProperty("apis").EnumerateArray().SingleOrDefault(item =>
            JsonElement.DeepEquals(item, JsonSerializer.SerializeToElement(api)));
    }

    private static bool Allows(RoleFeatures role, JsonElement api)
    {
        var operation = api.GetProperty("operation").GetString()!;
        var feature = api.GetProperty("linkedFeatures").GetString()!;
        var use = api.GetProperty("uses")[0];
        var key = RoleFeatures.ScopeKey(feature, operation, use);
        var ranges = role.ReadScopes();
        return role.MachineSubjects is ["service"] && role.Features.Contains(feature) &&
            ranges.GetValueOrDefault(key) == "all" && use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
            {
                var k = RoleFeatures.FieldKey(key, field.Name);
                if (operation == "FileRead.Members" && field.Name == "name" &&
                    ranges.GetValueOrDefault(k) == "hidden") return true;
                return ranges.GetValueOrDefault(k) == "plain" && field.Value.GetProperty("permissions")
                    .EnumerateArray().All(p => ranges.GetValueOrDefault(k + "/" + p.GetString()) == p.GetString());
            });
    }

    public async Task<(string Snapshot, JsonElement[] Assignments, string AuthorizationVersion)?> EvaluateAsync(
        Guid actor, string clientId, string operation, string revision, string decisionId, string executor, CancellationToken ct)
    {
        var catalog = await manifests.CurrentAsync("File", ct);
        if (PermissionManifest.CatalogRevision(catalog) != revision) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var rows = new List<JsonElement>();
        var fingerprint = "";
        if (operation == "FileRead.Retirement" &&
            catalog.SingleOrDefault(m => m.Module == "FileCutover")?.ModuleVersion == "2.0.0" &&
            catalog.SingleOrDefault(m => m.Module == "FileRead")?.Effective() is { } reads &&
            (await roles.MandatoryAsync("File", "FileRead", ct)).Count == 0 &&
            Approved("File.Read", reads, operation) is { ValueKind: JsonValueKind.Object } check &&
            await machines.ResolveAsync(clientId, "File", ct) is { } cleaner &&
            cleaner.Identity.Enabled && cleaner.Identity.Id == actor &&
            cleaner.Identity.Kind == "service" && cleaner.Identity.Application == "Assistant" &&
            cleaner.Roles is [var dedicated] && dedicated.Features is ["ConfirmRetirement"] &&
            Allows(dedicated, check) && await identities.IsDedicatedAsync(dedicated.RoleId, actor, ct))
        {
            rows.Add(JsonSerializer.SerializeToElement(new
            {
                source = "machine", sourceId = decisionId + "-0", roleId = dedicated.RoleId,
                organizationId = (Guid?)null, feature = "ConfirmRetirement", resource = "RetiredVersion",
                action = "Read", purpose = "retention", boundary = "global", mandatory = new { type = "all" },
                fields = check.GetProperty("uses")[0].GetProperty("fieldCeiling")
            }));
        }
        if (operation is "FileRead.Revision" or "FileRead.Members" &&
            catalog.SingleOrDefault(m => m.Module == "FileCutover")?.ModuleVersion == "2.0.0" &&
            catalog.SingleOrDefault(m => m.Module == "FileSource")?.Effective() is { } module &&
            catalog.SingleOrDefault(m => m.Module == "VersionGrants")?.Effective() is { } grants &&
            (await roles.MandatoryAsync("File", "FileSource", ct)).Count == 0 &&
            (await roles.MandatoryAsync("File", "VersionGrants", ct)).Count == 0 &&
            await machines.ResolveAsync(clientId, "File", ct) is { } machine &&
            machine.Identity.Enabled && machine.Identity.Id == actor &&
            machine.Identity.Kind == "service" && machine.Identity.Application == "Assistant")
        {
            JsonElement[] dependencies = [Approved("file-source", module, "FileRead.Revision"),
                Approved("file-source", module, "FileRead.Members"),
                Approved("File.VersionGrants", grants, "File.Eligibility.Index")];
            if (dependencies.All(api => api.ValueKind == JsonValueKind.Object))
            {
                var api = dependencies.Single(a => a.GetProperty("operation").GetString() == operation);
                var use = api.GetProperty("uses")[0];
                var eligible = new List<Guid>();
                foreach (var role in machine.Roles.OrderBy(r => r.RoleId))
                {
                    if (!role.Features.All(f => f is "VersionIndex" or "IndexMetadata" or "IndexContent" or "IndexRevision" or "IndexMembers") ||
                        !dependencies.All(a => Allows(role, a)) || !await identities.IsDedicatedAsync(role.RoleId, actor, ct)) continue;
                    eligible.Add(role.RoleId);
                    var fields = JsonNode.Parse(use.GetProperty("fieldCeiling").GetRawText())!;
                    if (operation == "FileRead.Members" && role.ReadScopes().GetValueOrDefault(
                        RoleFeatures.FieldKey(RoleFeatures.ScopeKey("IndexMembers", operation, use), "name")) == "hidden")
                        fields["name"]!["read"] = "hidden";
                    rows.Add(JsonSerializer.SerializeToElement(new
                    {
                        source = "machine", sourceId = $"{decisionId}-{rows.Count}", roleId = role.RoleId,
                        organizationId = (Guid?)null, feature = api.GetProperty("linkedFeatures"), resource = use.GetProperty("resource"),
                        action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
                        boundary = "global", mandatory = new { type = "all" }, fields
                    }));
                }
                fingerprint = Hash(new
                {
                    actor, clientId, revision, machine.Identity.Version, dependencies, eligible,
                    roles = machine.Roles.OrderBy(r => r.RoleId).Select(r => new { r.RoleId, r.Version, r.Features, r.MachineSubjects, r.Ranges })
                });
            }
        }
        var snapshot = Hash(new { actor, executor, revision, decisionId, operation, fingerprint, rows });
        await log.SaveAsync(new AdminSecurityLogContext(denied: rows.Count == 0)
        {
            Action = rows.Count == 0 ? "MachineDenied" : "MachineAllowed",
            ClientId = "File", UserName = $"machine:{actor:D}",
            ExtraProperties = { ["TargetId"] = operation, ["After"] = $"service {executor} {decisionId} {revision} {snapshot} {clientId}" }
        });
        return rows.Count == 0 ? null : (snapshot, rows.ToArray(), fingerprint);
    }

    public async Task<(string Snapshot, JsonElement[] Assignments)?> TaskAsync(Guid actor, string clientId,
        string application, string operation, string revision, string decisionId, string executor, Guid taskId, CancellationToken ct)
    {
        var dispatch = application == "File";
        var cleanup = operation == "FileQa.Retire";
        var task = cleanup ? "FileQa.Cleanup" : dispatch ? "FileSource.Dispatch" : "Knowledge.Sync";
        var jobs = cleanup ? "FileJobs" : dispatch ? "FileSourceJobs" : "KnowledgeJobs";
        var module = cleanup ? "FileQa" : dispatch ? "FileSource" : "KnowledgeSync";
        var catalog = await manifests.CurrentAsync(application, ct);
        if (PermissionManifest.CatalogRevision(catalog) != revision) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var rows = new List<JsonElement>();
        if ((application, operation) is (("File", "FileSource.Send") or
                ("Assistant", "Knowledge.Consume" or "Knowledge.Reconcile" or "FileQa.Retire")) &&
            catalog.SingleOrDefault(m => m.Module == jobs)?.Effective() is { } admission &&
            catalog.SingleOrDefault(m => m.Module == module)?.Effective() is { } data &&
            Approved(cleanup ? "Assistant.FileJobs" : dispatch ? "file-source-jobs" : "knowledge-jobs", admission, task).ValueKind == JsonValueKind.Object &&
            Approved(cleanup ? "Assistant.FileQa" : dispatch ? "file-source" : "knowledge-sync", data, operation) is { ValueKind: JsonValueKind.Object } api &&
            (await roles.MandatoryAsync(application, module, ct)).Count == 0 &&
            await machines.ResolveAsync(clientId, application, ct) is { } machine &&
            machine.Identity.Enabled && machine.Identity.Id == actor && machine.Identity.Application == application &&
            machine.Identity.Kind == "service" && machine.Roles.Count == 1)
        {
            var role = machine.Roles.Single();
            if (role.Features.Contains(task) && role.Features.All(code => code == task || code == operation ||
                    !dispatch && !cleanup && code is "Knowledge.Consume" or "Knowledge.Reconcile") &&
                Allows(role, api) &&
                await identities.IsDedicatedAsync(role.RoleId, actor, ct))
            {
                var use = api.GetProperty("uses")[0];
                rows.Add(JsonSerializer.SerializeToElement(new
                {
                    source = "machine", sourceId = decisionId + "-0", roleId = role.RoleId,
                    organizationId = (Guid?)null, feature = operation, resource = use.GetProperty("resource"),
                    action = use.GetProperty("action"), purpose = operation, boundary = "global",
                    mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
                }));
            }
        }
        var snapshot = Hash(new { actor, executor, revision, decisionId, operation, taskId, rows });
        await log.SaveAsync(new AdminSecurityLogContext(denied: rows.Count == 0)
        {
            Action = rows.Count == 0 ? "MachineDenied" : "MachineAllowed",
            ClientId = application, UserName = $"machine:{actor:D}",
            ExtraProperties = { ["TargetId"] = operation, ["After"] = $"task {executor} {decisionId} {revision} {snapshot} {clientId} {taskId:D}" }
        });
        return rows.Count == 0 ? null : (snapshot, rows.ToArray());
    }

    private static string Hash(object value) => Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
