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
    private readonly IdentitySecurityLogManager audit;

    public MachinePolicy(MachineManager manager, IManifestRepository manifests, IdentitySecurityLogManager audit)
    {
        this.manager = manager;
        this.manifests = manifests;
        this.audit = audit;
    }

    public async Task<(string Revision, JsonElement[] Apis)> RoutesAsync(string application, CancellationToken ct)
    {
        var active = await manifests.CurrentAsync(application, ct);
        var apis = active.SelectMany(m => m.Effective().GetProperty("apis").EnumerateArray())
            .Where(api => !api.TryGetProperty("entryKind", out var kind) || kind.GetString() == "http").ToArray();
        return (PermissionManifest.CatalogRevision(active), apis);
    }

    public async Task<string?> EvaluateAsync(Guid machineId, string clientId, string application, string api,
        string operation, string stage, string revision, string decisionId, CancellationToken ct)
    {
        var (current, entries) = await RoutesAsync(application, ct);
        if (current != revision) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var entry = entries.SingleOrDefault(e => e.GetProperty("code").GetString() == api);
        var resolved = await manager.ResolveAsync(clientId, application, ct);
        string? snapshot = null;
        if (resolved is { } actor && actor.Identity.Id == machineId &&
            FeatureRule.Allows(entry, operation, actor.Roles.SelectMany(r => r.Features).ToHashSet(StringComparer.Ordinal),
                actor.Identity.Kind) && entry.GetProperty("uses").GetArrayLength() == 0)
        {
            snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
            {
                application, api, operation, machineId, clientId, stage, revision, actor.Identity.Version,
                roles = actor.Roles.OrderBy(r => r.RoleId).Select(r => new { r.RoleId, r.Version })
            })));
        }
        await audit.SaveAsync(new AdminSecurityLogContext(denied: snapshot == null)
        {
            Action = snapshot == null ? "MachineDenied" : "MachineAllowed", ClientId = application,
            UserName = $"machine:{machineId:D}",
            ExtraProperties = { ["TargetId"] = entry.ValueKind == JsonValueKind.Object ? api : "unknown",
                ["After"] = $"{stage} {clientId} {decisionId} {revision} {snapshot}" }
        });
        return snapshot;
    }
}
