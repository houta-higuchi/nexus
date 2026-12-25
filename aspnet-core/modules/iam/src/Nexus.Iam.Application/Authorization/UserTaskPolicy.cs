using System.Security.Cryptography;
using System.Text.Json;
using Nexus.Iam.Auditing;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Roles;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Identity;

namespace Nexus.Iam.Authorization;

public sealed class UserTaskPolicy : IUserTaskPolicy, ITransientDependency
{
    private readonly IManifestRepository manifests;
    private readonly IRoleRepository roles;
    private readonly IScopedRoleRepository scoped;
    private readonly IdentitySecurityLogManager audit;

    public UserTaskPolicy(IManifestRepository manifests, IRoleRepository roles, IScopedRoleRepository scoped,
        IdentitySecurityLogManager audit)
    {
        this.manifests = manifests;
        this.roles = roles;
        this.scoped = scoped;
        this.audit = audit;
    }

    public async Task<string?> EvaluateAsync(Guid actor, Guid taskId, string source, string worker, string application,
        string api, string operation, string stage, string revision, string decisionId, CancellationToken ct)
    {
        var active = await manifests.CurrentAsync(application, ct);
        if (PermissionManifest.CatalogRevision(active) != revision)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var entry = active.SelectMany(m => m.Effective().GetProperty("apis").EnumerateArray())
            .SingleOrDefault(e => e.GetProperty("code").GetString() == api);
        string? snapshot = null;
        if (entry.ValueKind == JsonValueKind.Object && entry.TryGetProperty("entryKind", out var kind) &&
            kind.GetString() == "task" && entry.GetProperty("uses").GetArrayLength() == 0 &&
            await roles.IsActiveAsync(actor, ct))
        {
            var prefix = application + ":";
            var features = RoleScope.Features(await scoped.SourcesAsync(actor, ct), null).Keys
                .Where(key => key.StartsWith(prefix, StringComparison.Ordinal))
                .Select(key => key[prefix.Length..]).ToHashSet(StringComparer.Ordinal);
            if (FeatureRule.Allows(entry, operation, features))
                snapshot = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    actor, taskId, source, worker, application, api, operation, stage, revision,
                    features = features.Order(StringComparer.Ordinal)
                })));
        }
        await audit.SaveAsync(new AdminSecurityLogContext(denied: snapshot == null)
        {
            Action = snapshot == null ? "TaskAllowed" : "TaskDenied", ClientId = application,
            UserName = actor.ToString("D"),
            ExtraProperties = { ["TargetId"] = taskId.ToString("D"),
                ["After"] = $"{stage} {source} {worker} {api} {operation} {decisionId} {revision} {snapshot}" }
        });
        return snapshot;
    }
}
