using System.Security.Cryptography;
using System.Text.Json;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Machines;

public sealed class MachinePolicy : IMachinePolicy, ITransientDependency
{
    private readonly MachineManager manager;
    private readonly IManifestRepository manifests;
    private readonly IMachineRepository identities;
    private readonly IdentitySecurityLogManager audit;

    public MachinePolicy(MachineManager manager, IManifestRepository manifests, IdentitySecurityLogManager audit,
        IMachineRepository identities)
    {
        this.manager = manager;
        this.identities = identities;
        this.manifests = manifests;
        this.audit = audit;
    }

    public Task<(string Revision, JsonElement[] Apis)> RoutesAsync(string application, CancellationToken ct) =>
        EntriesAsync(application, "http", ct);

    private async Task<(string Revision, JsonElement[] Apis)> EntriesAsync(string application, string entryKind,
        CancellationToken ct)
    {
        var active = await manifests.CurrentAsync(application, ct);
        var apis = active.SelectMany(m => m.Effective().GetProperty("apis").EnumerateArray())
            .Where(api => (api.TryGetProperty("entryKind", out var kind) ? kind.GetString() : "http") == entryKind).ToArray();
        return (PermissionManifest.CatalogRevision(active), apis);
    }

    public async Task<string?> EvaluateAsync(Guid machineId, string clientId, string application, string api,
        string operation, string stage, string revision, string decisionId, CancellationToken ct, Guid? taskId = null,
        (Guid Organization, string Device)? report = null)
    {
        var (current, entries) = await EntriesAsync(application, stage == "task" ? "task" : "http", ct);
        if (current != revision) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var entry = entries.SingleOrDefault(e => e.GetProperty("code").GetString() == api);
        var resolved = await manager.ResolveAsync(clientId, application, ct);
        string? snapshot = null;
        var cleanup = (application, api) is ("Assistant", "Attachment.Purge") or
            ("File", "FileAttachment.Expire" or "FileStatistics.Expire");
        if (resolved is { } actor && actor.Identity.Id == machineId &&
            (!cleanup || stage == "task" && actor.Identity.Application == application &&
                actor.Identity.RoleIds is [var id] && actor.Roles is [var role] && role.RoleId == id &&
                role.Features is [var feature] && feature == api && role.MachineSubjects is ["service"] &&
                await identities.IsDedicatedAsync(id, machineId, ct)) &&
            (report is { } source
                ? stage == "service" && actor.Identity.AllowsReport(source.Organization, source.Device)
                : stage == "gateway" || !actor.Identity.RequiresFactory()) &&
            (stage != "task" || taskId.HasValue && actor.Identity.Kind == "service" &&
                entry.ValueKind == JsonValueKind.Object && entry.GetProperty("mode").GetString() == "service") &&
            FeatureRule.Allows(entry, operation, actor.Roles.SelectMany(r => r.Features).ToHashSet(StringComparer.Ordinal),
                actor.Identity.Kind) && entry.GetProperty("uses").GetArrayLength() == 0)
        {
            snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                application, api, operation, machineId, clientId, stage, revision, taskId, actor.Identity.Version,
                organization = report?.Organization, sourceDevice = report?.Device,
                roles = actor.Roles.OrderBy(r => r.RoleId).Select(r => new { r.RoleId, r.Version })
            })));
        }
        var sourceDetail = report is { } data
            ? $" factory={data.Organization:D} device={JsonSerializer.Serialize(data.Device)}" : "";
        await audit.SaveAsync(new AdminSecurityLogContext(denied: snapshot == null)
        {
            Action = snapshot == null ? "MachineDenied" : "MachineAllowed", ClientId = application,
            UserName = $"machine:{machineId:D}",
            ExtraProperties = { ["TargetId"] = entry.ValueKind == JsonValueKind.Object ? api : "unknown",
                ["After"] = $"{stage} {clientId} {decisionId} {revision} {snapshot}" + (taskId == null ? "" : $" {taskId:D}") + sourceDetail }
        });
        return snapshot;
    }
}
