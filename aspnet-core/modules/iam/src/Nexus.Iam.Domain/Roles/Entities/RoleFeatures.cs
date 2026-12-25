using System.Text.Json;
using Nexus.Iam.Errors;
using Nexus.Iam.Manifests;
using Nexus.Iam.Users;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class RoleFeatures
{
    private readonly Guid _roleId;
    private readonly string _roleName;
    private readonly string _application;
    private string[] _features;
    private long _version;
    private string? _ranges;
    private string[]? _machineSubjects;

    public RoleFeatures(Guid roleId, string roleName, string application)
    {
        _roleId = roleId;
        _roleName = roleName;
        _application = application;
        _features = [];
    }

    public Guid RoleId { get { return _roleId; } }
    public string RoleName { get { return _roleName; } }
    public string Application { get { return _application; } }
    public string[] Features { get { return _features.ToArray(); } }
    public string[]? MachineSubjects { get { return _machineSubjects?.ToArray(); } }
    public long Version { get { return _version; } }

    public string? Ranges { get { return _ranges; } }

    public Dictionary<string, string> ReadScopes() =>
        _ranges == null ? [] : JsonSerializer.Deserialize<Dictionary<string, string>>(_ranges)!;

    public static string ScopeKey(string feature, string operation, JsonElement use) =>
        string.Join("/", new[] { feature, operation, use.GetProperty("resource").GetString()!,
            use.GetProperty("action").GetString()!, use.GetProperty("purpose").GetString()! }
            .Select(Uri.EscapeDataString));

    public static Dictionary<string, string> Contributions(IEnumerable<PermissionManifest> manifests)
    {
        var contributions = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var api in manifests.SelectMany(m => m.Effective().GetProperty("apis").EnumerateArray()))
        foreach (var use in api.GetProperty("uses").EnumerateArray())
        {
            if (!use.TryGetProperty("contributingFeatures", out var features)) continue;
            foreach (var entry in features.EnumerateArray())
            {
                var feature = entry.GetString()!;
                contributions[ScopeKey(feature, api.GetProperty("operation").GetString()!, use)] = feature;
            }
        }
        return contributions;
    }

    public static bool SupportsMachine(string kind) =>
        kind is "service" or "external" or "factoryGateway" or "device";

    public string Revision(List<PermissionManifest> manifests, IReadOnlyList<RowPolicy> policies)
    {
        var current = $"{PermissionManifest.CatalogRevision(manifests)}.{Version}";
        var referenced = ReadScopes().Values.ToHashSet(StringComparer.Ordinal);
        var policyVersion = policies.Where(p => referenced.Contains(p.Scope)).Sum(p => p.Version);
        return policyVersion == 0 ? current : $"{current}.{policyVersion}";
    }

    public void Replace(List<PermissionManifest> manifests, string revision, string[]? features,
        Dictionary<string, string> scopes, string[]? machineSubjects, IReadOnlyList<RowPolicy> policies)
    {
        if (RoleName == AdministratorGuard.Role) throw new BusinessException(RoleErrorCodes.ProtectedRole);
        if (revision != Revision(manifests, policies)) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var available = manifests.SelectMany(x => x.Read().GetProperty("features").EnumerateArray())
            .Select(x => x.GetProperty("code").GetString()!).ToHashSet(StringComparer.Ordinal);
        if (features == null || !available.IsSupersetOf(features))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        var contributions = Contributions(manifests);
        var shared = policies.Where(p => p.Application == Application).Select(p => p.Scope).ToHashSet();
        if (scopes.Any(pair => !contributions.TryGetValue(pair.Key, out var feature) || !features.Contains(feature) ||
            pair.Value is not ("self" or "organization" or "subtree" or "all") && !shared.Contains(pair.Value)))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        if (machineSubjects is { Length: > 0 } &&
            (machineSubjects.Any(kind => !SupportsMachine(kind)) || scopes.ContainsValue("self") ||
                scopes.Values.Any(shared.Contains)))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _machineSubjects = machineSubjects?.Distinct().Order(StringComparer.Ordinal).ToArray();
        _ranges = scopes.Count == 0 ? null : JsonSerializer.Serialize(scopes);
        _features = features.Distinct().Order(StringComparer.Ordinal).ToArray();
        _version = checked(_version + 1);
    }
}
