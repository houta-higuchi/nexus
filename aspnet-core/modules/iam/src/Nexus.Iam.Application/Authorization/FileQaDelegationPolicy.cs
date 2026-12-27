using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.Authentication;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Machines;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Nexus.Iam.Sessions;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class FileQaDelegationPolicy : IFileQaDelegationPolicy, ITransientDependency
{
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IScopedRoleRepository scoped;
    private readonly MachineManager machines;
    private readonly IMachineRepository identities;
    private readonly IFileQaCallRepository calls;
    private readonly IdentitySecurityLogManager audit;
    private readonly SessionManager sessions;
    private readonly ILoginAppService login;
    private readonly TimeProvider time;
    private readonly IConfiguration settings;
    private static readonly JsonElement bridge = Contract("Assistant.FileBridge");
    private static readonly JsonElement jobs = Contract("Assistant.FileJobs");
    private static readonly JsonElement qa = Contract("Assistant.FileQa");
    private static readonly JsonElement reads = Contract("File.Read");
    private static readonly JsonElement attachment = Contract("Attachment");
    private static readonly JsonElement statistics = Contract("Statistics");
    private static readonly JsonElement fileAttachment = Contract("FileAttachment");
    private static readonly JsonElement fileStatistics = Contract("FileStatistics");

    public FileQaDelegationPolicy(IManifestRepository manifests, IRoleRepository roles, IScopedRoleRepository scoped,
        MachineManager machines, IMachineRepository identities, IFileQaCallRepository calls, IdentitySecurityLogManager audit, SessionManager sessions,
        ILoginAppService login, TimeProvider time, IConfiguration settings)
    {
        this.manifests = manifests;
        this.roles = roles;
        this.scoped = scoped;
        this.machines = machines;
        this.identities = identities;
        this.calls = calls;
        this.audit = audit;
        this.sessions = sessions;
        this.login = login;
        this.time = time;
        this.settings = settings;
    }

    private static JsonElement Contract(string name)
    {
        using var stream = typeof(FileQaDelegationPolicy).Assembly.GetManifestResourceStream(name)!;
        var body = JsonNode.Parse(stream)!;
        foreach (var item in body["apis"]!.AsArray()) item!["enabled"] = true;
        return JsonSerializer.SerializeToElement(body);
    }

    private async Task<JsonElement?> EntryAsync(JsonElement request, string module, JsonElement contract, CancellationToken ct)
    {
        var application = request.GetProperty("application").GetString()!;
        var active = await manifests.CurrentAsync(application, ct);
        if (PermissionManifest.CatalogRevision(active) != request.GetProperty("revision").GetString())
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        if (application == "File" && active.SingleOrDefault(m => m.Module == "FileCutover")?.ModuleVersion != "2.0.0" ||
            active.SingleOrDefault(m => m.Module == module)?.Effective() is not { } body ||
            !JsonElement.DeepEquals(body.GetProperty("resources"), contract.GetProperty("resources")) ||
            (await roles.MandatoryAsync(application, module, ct)).Count != 0) return null;
        var code = request.GetProperty("api").GetString();
        var api = body.GetProperty("apis").EnumerateArray().SingleOrDefault(x => x.GetProperty("code").GetString() == code);
        return api.ValueKind == JsonValueKind.Object &&
            contract.GetProperty("apis").EnumerateArray().Any(x => JsonElement.DeepEquals(api, x)) ? api : null;
    }

    public async Task<(string Snapshot, JsonElement[] Assignments)?> VerifyMachineAsync(Guid machine, string clientId,
        JsonElement entry, string decisionId, string executor, CancellationToken ct)
    {
        var scopedTask = entry.GetProperty("api").GetString() == "Attachment.VerifyTask";
        var module = scopedTask ? "Attachment" : "FileQa";
        var feature = scopedTask ? "Attachment.VerifyTask" : "Assistant.FileQa.VerifyTask";
        if (settings[$"Authorization:{module}:Verification:ClientId"] != clientId ||
            !Guid.TryParseExact(settings[$"Authorization:{module}:Verification:RoleId"], "D", out var id) || id == Guid.Empty ||
            await EntryAsync(entry, module, scopedTask ? attachment : qa, ct) is not { } api ||
            await machines.ResolveAsync(clientId, "Assistant", ct) is not { } caller ||
            caller.Identity is not { Kind: "service", Application: "IAM", Enabled: true } ||
            caller.Identity.Id != machine || caller.Identity.RoleIds is not [var only] || only != id ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            role.Features is not [var enabled] || enabled != feature || !await identities.IsDedicatedAsync(id, machine, ct) ||
            role.ReadScopes().GetValueOrDefault(RoleFeatures.ScopeKey(feature, module + ".VerifyTask", api.GetProperty("uses")[0])) != "all")
            return null;
        var assignment = JsonSerializer.SerializeToElement(new
        {
            source = "machine", sourceId = decisionId, roleId = id, organizationId = (Guid?)null, feature,
            resource = api.GetProperty("uses")[0].GetProperty("resource"), action = "Read", purpose = scopedTask ? "verifyTask" : "verify", boundary = "global", mandatory = new { type = "all" },
            fields = new Dictionary<string, string>()
        });
        var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { entry, machine, assignment })));
        await audit.SaveAsync(new AdminSecurityLogContext(false)
        {
            Action = "ApiAllowed", ClientId = "Assistant", UserName = machine.ToString("D"),
            ExtraProperties = { ["TargetId"] = module + ".VerifyTask", ["After"] = $"{executor} {decisionId} {clientId} {snapshot}" }
        });
        return (snapshot, [assignment]);
    }

    private async Task<(Guid Id, RoleFeatures Role)?> ServiceAsync(string clientId, Guid roleId, bool task, CancellationToken ct)
    {
        if (await machines.ResolveAsync(clientId, "File", ct) is not { } caller ||
            caller.Identity is not { Kind: "service", Application: "Assistant", Enabled: true } ||
            caller.Identity.RoleIds is not [var only] || only != roleId ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            role.Features.Any(f => f is not ("QaCheck" or "QaContent" or "QaMetadata") && (task || f is not ("QaCurrent" or "PreviewLines" or "PreviewPage" or "OriginalDownload"))) ||
            !await identities.IsDedicatedAsync(roleId, caller.Identity.Id, ct)) return null;
        return (caller.Identity.Id, role);
    }

    public async Task<bool> IsGrantTargetAsync(JsonElement target, Guid actor, CancellationToken ct)
    {
        var id = target.GetProperty("roleId").GetGuid();
        var principal = target.GetProperty("principal").GetString();
        var purpose = target.GetProperty("purpose").GetString();
        if (principal is not ("online" or "worker") || target.GetProperty("scope").GetString() != "global" ||
            target.GetProperty("organizationId").ValueKind != JsonValueKind.Null || purpose != "qa" && !(principal == "online" && purpose is "preview" or "download") ||
            (await scoped.SourcesAsync(actor, ct)).Any(x => x.RoleId == id)) return false;
        var binding = settings.GetSection("Authorization:FileQa:Bindings").GetChildren().SingleOrDefault(x =>
            Guid.TryParse(x["RoleId"], out var configured) && configured == id && x["Purpose"] == "qa");
        if (binding?["Mode"] != (principal == "worker" ? "onBehalfTask" : "delegated")) return false;
        if (binding?["ClientId"] is not { Length: > 0 } client ||
            await ServiceAsync(client, id, principal == "worker", ct) is not { } service) return false;
        foreach (var op in binding.GetSection(purpose == "download" ? "DownloadOperations" : purpose == "preview" ? "PreviewOperations" : "Operations").GetChildren())
        {
            var entry = JsonSerializer.SerializeToElement(new { application = "File", api = op.Value, revision = binding["TargetRevision"] });
            if (await EntryAsync(entry, "FileRead", reads, ct) is { } api &&
                api.GetProperty("uses")[0].GetProperty("purpose").GetString() == purpose &&
                ServiceRow(service.Role, api, "grant") is { } row && Covers([row], api.GetProperty("uses")[0])) return true;
        }
        return false;
    }

    private static JsonElement? ServiceRow(RoleFeatures role, JsonElement api, string sourceId)
    {
        var feature = api.GetProperty("linkedFeatures").GetString()!;
        var use = api.GetProperty("uses")[0];
        var key = RoleFeatures.ScopeKey(feature, api.GetProperty("operation").GetString()!, use);
        var scopes = role.ReadScopes();
        if (!role.Features.Contains(feature) || scopes.GetValueOrDefault(key) != "all") return null;
        return Row("machine", sourceId, role.RoleId, null, feature, use,
            field => scopes.GetValueOrDefault(RoleFeatures.FieldKey(key, field)));
    }

    private static JsonElement? Row(string source, string sourceId, Guid roleId, Guid? organizationId, string feature,
        JsonElement use, Func<string, string?> permission)
    {
        var fields = new Dictionary<string, object>();
        foreach (var field in use.GetProperty("fieldCeiling").EnumerateObject())
        {
            var read = permission(field.Name) ?? "hidden";
            if (read is not ("plain" or "hidden")) return null;
            fields.Add(field.Name, new { read, permissions = Array.Empty<string>() });
        }
        return JsonSerializer.SerializeToElement(new
        {
            source, sourceId, roleId, organizationId, feature, resource = "FileVersion", action = "Read", purpose = use.GetProperty("purpose"),
            boundary = organizationId.HasValue ? "organization" : "global", mandatory = new { type = "all" }, fields
        });
    }

    private static bool Covers(List<JsonElement> rows, JsonElement use) =>
        rows.Count > 0 && use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
            rows.Any(row => row.GetProperty("fields").GetProperty(field.Name).GetProperty("read").GetString() == "plain"));

    private static readonly JsonElement selection = Contract("File.Selection");

    private static bool Complete(JsonElement api, string range, Func<string, string?> setting)
    {
        var use = api.GetProperty("uses")[0];
        var key = RoleFeatures.ScopeKey(api.GetProperty("linkedFeatures").GetString()!, api.GetProperty("operation").GetString()!, use);
        return setting(key) == range && use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
        {
            var name = RoleFeatures.FieldKey(key, field.Name);
            return (field.Value.GetProperty("read").GetString() == "hidden" || setting(name) == "plain") &&
                field.Value.GetProperty("permissions").EnumerateArray().All(p => setting(name + "/" + p.GetString()) == p.GetString());
        });
    }

    private static JsonElement LaunchRow(JsonElement api, Guid id, string sourceId, bool machine)
    {
        var use = api.GetProperty("uses")[0];
        return JsonSerializer.SerializeToElement(new
        {
            roleId = id, sourceId, source = machine ? "machine" : "global", organizationId = (Guid?)null,
            boundary = machine ? "global" : "self", feature = api.GetProperty("linkedFeatures"),
            resource = use.GetProperty("resource"), action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
            mandatory = new { type = "all" }, fields = use.GetProperty("fieldCeiling")
        });
    }

    private async Task<JsonElement[]> OwnerAsync(Guid actor, JsonElement entry, string decisionId, CancellationToken ct)
    {
        var code = entry.GetProperty("api").GetString()!;
        var module = code.Split('.')[0];
        var contract = module switch
        {
            "Attachment" => attachment,
            "Statistics" => statistics,
            _ => qa
        };
        if (entry.GetProperty("application").GetString() != "Assistant" ||
            module is not ("Attachment" or "Statistics") && code is not ("FileQa.Issue" or "FileQa.Redeem" or "FileQa.Read" or "FileQa.Delete" or
                "FileQa.Search" or "FileQa.Latest" or "FileQa.Ask" or "FileQa.Regenerate" or "FileQa.Reanalyze" or "FileQa.RunRead" or "FileQa.Events" or "FileQa.Evidence" or "FileQa.Preview" or "FileQa.Download" or "FileQa.Steer" or "FileQa.Cancel" or "FileQa.Tasks" or "FileQa.Ack" or
                "FileQa.Parse" or "FileQa.Retrieve" or "FileQa.Expand" or "FileQa.Tool" or "FileQa.Rerank" or "FileQa.Model" or "FileQa.Publish" or "FileQa.Meter") ||
            await EntryAsync(entry, module, contract, ct) is not { } api ||
            module != "FileQa" && (api.GetProperty("mode").GetString() != "feature" || api.GetProperty("uses").GetArrayLength() != 1) ||
            !await roles.IsActiveAsync(actor, ct)) return [];
        var grants = await scoped.SourcesAsync(actor, ct);
        if (!grants.Any(g => g.Feature == "Assistant.Access" && g.Organization == null)) return [];
        var feature = "Assistant:" + api.GetProperty("linkedFeatures").GetString();
        var rows = new List<JsonElement>();
        foreach (var g in grants.Where(g => g.Feature == feature && g.Origin == "global" && g.Organization == null))
        {
            if (g.RoleId is Guid id && Complete(api, "self", key => g.Range(feature, key)) &&
                await roles.FeaturesAsync(id, "Assistant", ct) is { MachineSubjects: not { Length: > 0 } })
                rows.Add(LaunchRow(api, id, $"{decisionId}-{rows.Count}", false));
        }
        return rows.ToArray();
    }

    public async Task<(string Snapshot, JsonElement[] Rows)?> SiteAsync(Guid actor, JsonElement entry, string decisionId,
        string executor, string stage, CancellationToken ct)
    {
        var rows = await OwnerAsync(actor, entry, decisionId, ct);
        var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { actor, entry, rows, stage })));
        await audit.SaveAsync(new AdminSecurityLogContext(rows.Length == 0)
        {
            Action = rows.Length == 0 ? "ApiDenied" : "ApiAllowed", ClientId = "Assistant", UserName = actor.ToString("D"),
            ExtraProperties = { ["TargetId"] = entry.GetProperty("operation").GetString(), ["After"] = $"{stage} {executor} {decisionId} {snapshot}" }
        });
        return rows.Length == 0 ? null : (snapshot, rows);
    }

    private async Task<(JsonElement[] Rows, JsonElement Machine)?> LaunchAsync(Guid actor, Guid machine, string client,
        Guid roleId, JsonElement source, JsonElement target, Guid decision, CancellationToken ct)
    {
        if (await EntryAsync(source, "FileSelection", selection, ct) is not { } launch ||
            await EntryAsync(target, "FileQa", qa, ct) is not { } api ||
            await machines.ResolveAsync(client, "Assistant", ct) is not { } caller ||
            caller.Identity is not { Application: "File", Kind: "service", Enabled: true } || caller.Identity.Id != machine ||
            caller.Identity.RoleIds is not [var only] || only != roleId ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            role.Features is not ["Assistant.FileQa.Issue"] || !await identities.IsDedicatedAsync(roleId, machine, ct))
            return null;
        var scope = role.ReadScopes();
        if (!Complete(api, "all", key => scope.GetValueOrDefault(key))) return null;
        var grants = await scoped.SourcesAsync(actor, ct);
        var access = RoleScope.Resolve(grants, "File.Access", "", "", "");
        if (!grants.Any(g => g.Feature == "File:LaunchAssistant" && (access.Contains(null) || access.Contains(g.Organization)) &&
            (Complete(launch, "all", key => g.Range(g.Feature, key)) ||
             g.Organization.HasValue && Complete(launch, "organization", key => g.Range(g.Feature, key))))) return null;
        var rows = await OwnerAsync(actor, target, decision.ToString("N"), ct);
        return rows.Length > 0 ? (rows, LaunchRow(api, roleId, $"{decision:N}-service", true)) : null;
    }

    private async Task<bool> TaskOwnerAsync(Guid actor, CancellationToken ct)
    {
        var grants = await scoped.SourcesAsync(actor, ct);
        if (!grants.Any(g => g.Feature == "Assistant.Access" && g.Organization == null)) return false;
        foreach (var grant in grants.Where(g => g.Feature == "Assistant:Attachment.Run" && g.Origin == "global" && g.Organization == null))
            if (grant.RoleId is Guid id && await roles.FeaturesAsync(id, "Assistant", ct) is { MachineSubjects: not { Length: > 0 } })
                return true;
        return false;
    }

    // Keep each grant complete and separate. The File executor matches actual local
    // organization, role and purpose before any row contributes to the result.
    private async Task<(JsonElement[] Rows, JsonElement Service)?> SharedScopeAsync(Guid actor, Guid machine, string clientId,
        Guid roleId, JsonElement api, bool task, Guid decision, CancellationToken ct)
    {
        var feature = api.GetProperty("code").GetString()!;
        var use = api.GetProperty("uses")[0];
        var key = RoleFeatures.ScopeKey(feature, feature, use);
        string[] eligible = feature.StartsWith("FileStatistics.", StringComparison.Ordinal)
            ? new[] { "FileStatistics.Freeze", "FileStatistics.Page", "FileStatistics.Input", "FileStatistics.Check" }
            : task ? ["FileAttachment.Check", "FileAttachment.Content"]
            : ["FileAttachment.Check", "FileAttachment.Content", "FileAttachment.Create", "FileAttachment.Lines", "FileAttachment.Original"];
        if (await machines.ResolveAsync(clientId, "File", ct) is not { } caller ||
            caller.Identity is not { Kind: "service", Application: "Assistant", Enabled: true } ||
            caller.Identity.Id != machine || caller.Identity.RoleIds is not [var only] || only != roleId ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            !role.Features.Contains(feature) || role.Features.Except(eligible).Any() ||
            !await identities.IsDedicatedAsync(roleId, machine, ct)) return null;
        var scopes = role.ReadScopes();
        if (!Complete(api, "all", name => scopes.GetValueOrDefault(name))) return null;
        var rows = new List<JsonElement>();
        foreach (var grant in (await scoped.SourcesAsync(actor, ct)).Where(g => g.Feature == "File:" + feature))
        {
            var range = grant.Range(grant.Feature, key);
            if (range is not ("all" or "organization") || range == "organization" && grant.Organization == null ||
                grant.Origin is not ("global" or "assignment" or "position") ||
                (grant.Origin == "global") != (grant.Organization == null) || grant.RoleId is not Guid id ||
                !Complete(api, range, name => grant.Range(grant.Feature, name)) ||
                await roles.FeaturesAsync(id, "File", ct) is not { MachineSubjects: not { Length: > 0 } }) continue;
            rows.Add(Assignment(grant.Origin, id, grant.Organization, rows.Count.ToString()));
        }
        return rows.Count == 0 ? null : (rows.ToArray(), Assignment("machine", roleId, null, "service"));

        JsonElement Assignment(string source, Guid id, Guid? organizationId, string suffix) => JsonSerializer.SerializeToElement(new
        {
            source, sourceId = $"{decision:N}-{suffix}", roleId = id, organizationId, feature,
            resource = use.GetProperty("resource"), action = use.GetProperty("action"), purpose = use.GetProperty("purpose"),
            boundary = organizationId.HasValue ? "organization" : "global", mandatory = new { type = "all" },
            fields = use.GetProperty("fieldCeiling")
        });
    }

    public async Task<(string Snapshot, JsonElement Subject, JsonElement Service)?> EvaluateAsync(Guid actor, Guid session,
        string presenter, Guid machine, string clientId, Guid roleId, JsonElement source, JsonElement target,
        JsonElement call, Guid? resolvedVersionId, Guid chain, Guid decision, string executor, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var callId = call.GetProperty("callId").GetGuid();
        var operation = target.GetProperty("operation").GetString()!;
        var issue = chain == decision;
        if (resolvedVersionId.HasValue != (operation == "FileRead.Current" && !issue) || resolvedVersionId == Guid.Empty)
            return await FinishAsync("Version");
        if (expiresAt <= now || !issue && !await calls.ConsumeAsync(callId, chain, now, ct))
            return await FinishAsync("Replay");
        var reverse = operation == "FileQa.Issue";
        var application = reverse ? "File" : "Assistant";
        var task = call.TryGetProperty("taskId", out _);
        var sourceApi = source.GetProperty("api").GetString();
        if (reverse && task || task != (sourceApi is "FileQa.Run" or "Attachment.Run")) return await FinishAsync("Source");
        if (!task && (await sessions.ValidateAsync(actor, session, false, ct) != SessionState.Active ||
            !await login.ClientEnabledAsync(presenter, application, ct)) ||
            task && !await roles.IsActiveAsync(actor, ct) ||
            await login.FindAuthorizedAsync(actor.ToString("D"), application, ct) == null)
            return await FinishAsync("Session");
        if (reverse)
        {
            if (await LaunchAsync(actor, machine, clientId, roleId, source, target, decision, ct) is not { } launch)
                return await FinishAsync("Launch");
            if (issue && !await calls.IssueAsync(callId, chain, expiresAt, now, ct)) return await FinishAsync("Replay");
            var stamp = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                actor, machine, clientId, source, target, call, launch.Rows, launch.Machine
            })));
            await FinishAsync("Allowed");
            return (stamp, JsonSerializer.SerializeToElement(new { subjectId = actor, kind = "user", assignments = launch.Rows }),
                JsonSerializer.SerializeToElement(new { subjectId = machine, kind = "service", clientId, assignments = new[] { launch.Machine } }));
        }
        if (operation.StartsWith("FileAttachment.", StringComparison.Ordinal) || operation.StartsWith("FileStatistics.", StringComparison.Ordinal))
        {
            var attachments = operation.StartsWith("FileAttachment.", StringComparison.Ordinal);
            var module = attachments ? "FileAttachment" : "FileStatistics";
            if (task)
            {
                if (!attachments || sourceApi != "Attachment.Run" || await EntryAsync(source, "Attachment", attachment, ct) == null ||
                    !await TaskOwnerAsync(actor, ct)) return await FinishAsync("Source");
            }
            else if ((await OwnerAsync(actor, source, decision.ToString("N"), ct)).Length == 0)
                return await FinishAsync("Source");
            if (await EntryAsync(target, module, attachments ? fileAttachment : fileStatistics, ct) is not { } api ||
                api.GetProperty("mode").GetString() != "delegated" ||
                await SharedScopeAsync(actor, machine, clientId, roleId, api, task, decision, ct) is not { } shared)
                return await FinishAsync("Assignment");
            if (issue && !await calls.IssueAsync(callId, chain, expiresAt, now, ct)) return await FinishAsync("Replay");
            var stamp = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                actor, machine, clientId, source, target, call, shared.Rows, shared.Service
            })));
            await FinishAsync("Allowed");
            return (stamp, JsonSerializer.SerializeToElement(new { subjectId = actor, kind = "user", assignments = shared.Rows }),
                JsonSerializer.SerializeToElement(new { subjectId = machine, kind = "service", clientId, assignments = new[] { shared.Service } }));
        }
        if (await EntryAsync(source, task ? "FileJobs" : "FileBridge", task ? jobs : bridge, ct) is not { } sourceEntry ||
            await EntryAsync(target, "FileRead", reads, ct) is not { } entry)
            return await FinishAsync("Operation");
        var grants = await scoped.SourcesAsync(actor, ct);
        if (!grants.Any(g => g.Feature == "Assistant.Access" && g.Organization == null) ||
            !grants.Any(g => g.Feature == ("Assistant:" + sourceEntry.GetProperty("linkedFeatures").GetString()) && g.Organization == null))
            return await FinishAsync("Source");
        var feature = entry.GetProperty("linkedFeatures").GetString()!;
        var use = entry.GetProperty("uses")[0];
        if (use.GetProperty("purpose").GetString() != call.GetProperty("purpose").GetString())
            return await FinishAsync("Purpose");
        if (await ServiceAsync(clientId, roleId, task, ct) is not { } caller || caller.Id != machine ||
            ServiceRow(caller.Role, entry, $"{decision:N}-service") is not { } service ||
            !Covers([service], use)) return await FinishAsync("Service");
        var key = RoleFeatures.ScopeKey(feature, operation, use);
        var rows = new List<JsonElement>();
        foreach (var grant in grants.Where(g => g.Feature == "File:" + feature))
        {
            var range = grant.Range(grant.Feature, key);
            if (range == null || range == "organization" && grant.Organization == null) continue;
            if (range is not ("all" or "organization") || grant.Origin is not ("global" or "assignment" or "position") ||
                (grant.Origin == "global") != (grant.Organization == null) || grant.RoleId is not Guid id ||
                await roles.FeaturesAsync(id, "File", ct) is not { } state || state.MachineSubjects is { Length: > 0 } ||
                Row(grant.Origin, $"{decision:N}-{rows.Count}", id, grant.Organization, feature, use,
                    field => grant.Range(grant.Feature, RoleFeatures.FieldKey(key, field))) is not { } row)
                return await FinishAsync("Assignment");
            rows.Add(row);
        }
        if (!Covers(rows, use)) return await FinishAsync("User");
        if (issue && !await calls.IssueAsync(callId, chain, expiresAt, now, ct)) return await FinishAsync("Replay");
        var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            actor, machine, clientId, source, target, call, resolvedVersionId, rows, service
        })));
        await FinishAsync("Allowed");
        return (snapshot, JsonSerializer.SerializeToElement(new { subjectId = actor, kind = "user", assignments = rows }),
            JsonSerializer.SerializeToElement(new { subjectId = machine, kind = "service", clientId, assignments = new[] { service } }));

        async Task<(string, JsonElement, JsonElement)?> FinishAsync(string result)
        {
            var denied = result != "Allowed";
            await audit.SaveAsync(new AdminSecurityLogContext(denied)
            {
                Action = denied ? "DelegatedCallDenied" : "DelegatedCallAllowed", ClientId = target.GetProperty("application").GetString(), UserName = actor.ToString("D"),
                ExtraProperties =
                {
                    ["TargetId"] = operation,
                    ["After"] = JsonSerializer.Serialize(new
                    {
                        chainId = chain.ToString("N"), decisionId = decision.ToString("N"), executor, machine, clientId,
                        source = source.GetProperty("application"), sourceApi = source.GetProperty("api"),
                        sourceOperation = source.GetProperty("operation"), sourceRevision = source.GetProperty("revision"),
                        application = target.GetProperty("application"), api = target.GetProperty("api"), operation,
                        revision = target.GetProperty("revision"), resource = operation.StartsWith("FileAttachment.", StringComparison.Ordinal) ? "PrivateAttachment" :
                            operation.StartsWith("FileStatistics.", StringComparison.Ordinal) ? "StatisticsManifest" :
                            operation == "FileQa.Issue" ? "QaLaunch" : "FileVersion",
                        callId, purpose = call.GetProperty("purpose"), result,
                        versionId = call.TryGetProperty("versionId", out var version) ? version.GetGuid() : (Guid?)null,
                        manifestId = call.TryGetProperty("id", out var manifest) ? manifest.GetGuid() : (Guid?)null,
                        taskId = call.TryGetProperty("taskId", out var job) ? job.GetGuid() : (Guid?)null
                    })
                }
            });
            return null;
        }
    }
}
