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
        const string feature = "Assistant.FileQa.VerifyTask";
        if (settings["Authorization:FileQa:Verification:ClientId"] != clientId ||
            !Guid.TryParseExact(settings["Authorization:FileQa:Verification:RoleId"], "D", out var id) || id == Guid.Empty ||
            await EntryAsync(entry, "FileQa", qa, ct) is not { } api ||
            await machines.ResolveAsync(clientId, "Assistant", ct) is not { } caller ||
            caller.Identity is not { Kind: "service", Application: "IAM", Enabled: true } ||
            caller.Identity.Id != machine || caller.Identity.RoleIds is not [var only] || only != id ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            role.Features is not [feature] || !await identities.IsDedicatedAsync(id, machine, ct) ||
            role.ReadScopes().GetValueOrDefault(RoleFeatures.ScopeKey(feature, "FileQa.VerifyTask", api.GetProperty("uses")[0])) != "all")
            return null;
        var assignment = JsonSerializer.SerializeToElement(new
        {
            source = "machine", sourceId = decisionId, roleId = id, organizationId = (Guid?)null, feature,
            resource = "QaTask", action = "Read", purpose = "verify", boundary = "global", mandatory = new { type = "all" },
            fields = new Dictionary<string, string>()
        });
        var snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { entry, machine, assignment })));
        await audit.SaveAsync(new AdminSecurityLogContext(false)
        {
            Action = "ApiAllowed", ClientId = "Assistant", UserName = machine.ToString("D"),
            ExtraProperties = { ["TargetId"] = "FileQa.VerifyTask", ["After"] = $"{executor} {decisionId} {clientId} {snapshot}" }
        });
        return (snapshot, [assignment]);
    }

    private async Task<(Guid Id, RoleFeatures Role)?> ServiceAsync(string clientId, Guid roleId, CancellationToken ct)
    {
        if (await machines.ResolveAsync(clientId, "File", ct) is not { } caller ||
            caller.Identity is not { Kind: "service", Application: "Assistant", Enabled: true } ||
            caller.Identity.RoleIds is not [var only] || only != roleId ||
            caller.Roles is not [var role] || role.MachineSubjects is not ["service"] ||
            role.Features.Any(f => f is not ("QaCheck" or "QaContent" or "QaMetadata")) ||
            !await identities.IsDedicatedAsync(roleId, caller.Identity.Id, ct)) return null;
        return (caller.Identity.Id, role);
    }

    public async Task<bool> IsGrantTargetAsync(JsonElement target, Guid actor, CancellationToken ct)
    {
        var id = target.GetProperty("roleId").GetGuid();
        var principal = target.GetProperty("principal").GetString();
        if (principal is not ("online" or "worker") || target.GetProperty("scope").GetString() != "global" ||
            target.GetProperty("organizationId").ValueKind != JsonValueKind.Null || target.GetProperty("purpose").GetString() != "qa" ||
            (await scoped.SourcesAsync(actor, ct)).Any(x => x.RoleId == id)) return false;
        var binding = settings.GetSection("Authorization:FileQa:Bindings").GetChildren().SingleOrDefault(x =>
            Guid.TryParse(x["RoleId"], out var configured) && configured == id && x["Purpose"] == "qa");
        if (binding?["Mode"] != (principal == "worker" ? "onBehalfTask" : "delegated")) return false;
        if (binding?["ClientId"] is not { Length: > 0 } client ||
            await ServiceAsync(client, id, ct) is not { } service) return false;
        foreach (var op in binding.GetSection("Operations").GetChildren())
        {
            var entry = JsonSerializer.SerializeToElement(new { application = "File", api = op.Value, revision = binding["TargetRevision"] });
            if (await EntryAsync(entry, "FileRead", reads, ct) is { } api &&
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
            source, sourceId, roleId, organizationId, feature, resource = "FileVersion", action = "Read", purpose = "qa",
            boundary = organizationId.HasValue ? "organization" : "global", mandatory = new { type = "all" }, fields
        });
    }

    private static bool Covers(List<JsonElement> rows, JsonElement use) =>
        rows.Count > 0 && use.GetProperty("fieldCeiling").EnumerateObject().All(field =>
            rows.Any(row => row.GetProperty("fields").GetProperty(field.Name).GetProperty("read").GetString() == "plain"));

    public async Task<(string Snapshot, JsonElement Subject, JsonElement Service)?> EvaluateAsync(Guid actor, Guid session,
        string presenter, Guid machine, string clientId, Guid roleId, JsonElement source, JsonElement target,
        JsonElement call, Guid chain, Guid decision, string executor, DateTimeOffset expiresAt, CancellationToken ct)
    {
        var now = time.GetUtcNow();
        var callId = call.GetProperty("callId").GetGuid();
        var operation = target.GetProperty("operation").GetString()!;
        var issue = chain == decision;
        if (expiresAt <= now || !issue && !await calls.ConsumeAsync(callId, chain, now, ct))
            return await FinishAsync("Replay");
        var task = call.TryGetProperty("taskId", out _);
        if (task != (source.GetProperty("api").GetString() == "FileQa.Run")) return await FinishAsync("Source");
        if (!task && (await sessions.ValidateAsync(actor, session, false, ct) != SessionState.Active ||
            !await login.ClientEnabledAsync(presenter, "Assistant", ct)) ||
            task && !await roles.IsActiveAsync(actor, ct) ||
            await login.FindAuthorizedAsync(actor.ToString("D"), "Assistant", ct) == null)
            return await FinishAsync("Session");
        if (await EntryAsync(source, task ? "FileJobs" : "FileBridge", task ? jobs : bridge, ct) == null ||
            await EntryAsync(target, "FileRead", reads, ct) is not { } entry)
            return await FinishAsync("Operation");
        var grants = await scoped.SourcesAsync(actor, ct);
        if (!grants.Any(g => g.Feature == "Assistant.Access" && g.Organization == null) ||
            !grants.Any(g => g.Feature == (task ? "Assistant:RunFileQa" : "Assistant:FileQa.DelegateQa") && g.Organization == null))
            return await FinishAsync("Source");
        var feature = entry.GetProperty("linkedFeatures").GetString()!;
        var use = entry.GetProperty("uses")[0];
        if (await ServiceAsync(clientId, roleId, ct) is not { } caller || caller.Id != machine ||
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
            actor, machine, clientId, source, target, call, rows, service
        })));
        await FinishAsync("Allowed");
        return (snapshot, JsonSerializer.SerializeToElement(new { subjectId = actor, kind = "user", assignments = rows }),
            JsonSerializer.SerializeToElement(new { subjectId = machine, kind = "service", clientId, assignments = new[] { service } }));

        async Task<(string, JsonElement, JsonElement)?> FinishAsync(string result)
        {
            var denied = result != "Allowed";
            await audit.SaveAsync(new AdminSecurityLogContext(denied)
            {
                Action = denied ? "DelegatedCallDenied" : "DelegatedCallAllowed", ClientId = "File", UserName = actor.ToString("D"),
                ExtraProperties =
                {
                    ["TargetId"] = operation,
                    ["After"] = JsonSerializer.Serialize(new
                    {
                        chainId = chain.ToString("N"), decisionId = decision.ToString("N"), executor, machine, clientId,
                        source = source.GetProperty("application"), sourceApi = source.GetProperty("api"),
                        sourceOperation = source.GetProperty("operation"), sourceRevision = source.GetProperty("revision"),
                        application = target.GetProperty("application"), api = target.GetProperty("api"), operation,
                        revision = target.GetProperty("revision"), resource = "FileVersion", callId, purpose = "qa", result,
                        taskId = call.TryGetProperty("taskId", out var job) ? job.GetGuid() : (Guid?)null
                    })
                }
            });
            return null;
        }
    }
}
