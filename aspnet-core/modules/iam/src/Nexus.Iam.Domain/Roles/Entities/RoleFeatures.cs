using System.Text.Json;
using Nexus.Domain.Shared.Authorization;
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

    public static string FieldKey(string scope, string field) => scope + "/" + Uri.EscapeDataString(field);

    public static string[] WriteOptions(IEnumerable<PermissionManifest> manifests) =>
        Options(manifests, "Edit", "write");

    public static string[] ExportOptions(IEnumerable<PermissionManifest> manifests) =>
        Options(manifests, "Export", "export");

    public static string[] QueryOptions(IEnumerable<PermissionManifest> manifests) =>
        new[] { "filter", "sort", "aggregate" }.SelectMany(permission =>
            Options(manifests, "Read", permission).Select(key => key + "/" + permission)).ToArray();

    private static string[] Options(IEnumerable<PermissionManifest> manifests, string action, string permission)
    {
        var options = new List<string>();
        foreach (var manifest in manifests)
        {
            var module = manifest.Effective();
            foreach (var api in module.GetProperty("apis").EnumerateArray())
            foreach (var use in api.GetProperty("uses").EnumerateArray())
            {
                var fileGrant = manifest.Application == "File" && manifest.Module == "FileGrants" &&
                    use.GetProperty("resource").GetString() == "GrantSource";
                var searchFilter = manifest.Application == "Assistant" && manifest.Module == "FileQa" &&
                    api.GetProperty("operation").GetString() == "FileQa.Search" && permission == "filter" &&
                    use.GetProperty("resource").GetString() == "QaConversation" && use.GetProperty("purpose").GetString() == "search";
                var taskSort = manifest.Application == "Assistant" && manifest.Module == "FileQa" &&
                    api.GetProperty("operation").GetString() == "FileQa.Tasks" && permission == "sort" &&
                    use.GetProperty("resource").GetString() == "QaConversation" && use.GetProperty("purpose").GetString() == "tasks";
                var launch = manifest.Application == "File" && manifest.Module == "FileSelection" &&
                    api.GetProperty("operation").GetString() == "File.Qa.Launch" &&
                    use.GetProperty("resource").GetString() == "QaChoice";
                var issue = manifest.Application == "Assistant" && manifest.Module == "FileQa" &&
                    api.GetProperty("operation").GetString() is "FileQa.Issue" or "FileQa.Redeem" or "FileQa.Latest" or "FileQa.Ask" or "FileQa.Regenerate" or "FileQa.Reanalyze" or "FileQa.Publish" &&
                    use.GetProperty("resource").GetString() is "QaLaunch" or "QaConversation";
                var attachment = (manifest.Application, manifest.Module, api.GetProperty("operation").GetString(),
                    use.GetProperty("resource").GetString()) is
                    ("Assistant", "Attachment", "Attachment.Upload" or "Attachment.Ask" or "Attachment.Reuse" or "Attachment.Publish", "PrivateConversation") or
                    ("File", "FileAttachment", "FileAttachment.Create", "PrivateAttachment");
                var create = permission == "write" && use.GetProperty("action").GetString() == "Create" && (launch || issue || attachment) ||
                    fileGrant && permission == "write" && use.GetProperty("action").GetString() == "Create" &&
                    api.GetProperty("operation").GetString() is "File.VersionGrant.GrantAll" or "File.VersionGrant.GrantService";
                if (!create && use.GetProperty("action").GetString() != action ||
                    !use.TryGetProperty("contributingFeatures", out var features)) continue;
                foreach (var field in Fields(module, use))
                {
                    if (field.Classification is not ("controlled" or "sensitive") ||
                        permission == "export" && field.Ceiling == "hidden" ||
                        action == "Read" && field.Ceiling != "plain" &&
                            !(searchFilter && field.Code == "text" && field.Ceiling == "hidden") &&
                            !(taskSort && field.Code == "createdAt" && field.Ceiling == "hidden") && !(fileGrant && permission == "filter" &&
                            field.Code == "userId" && api.GetProperty("operation").GetString() == "File.VersionGrant.Remaining") ||
                        !Allows(use, field.Code, permission)) continue;
                    foreach (var feature in features.EnumerateArray())
                        options.Add(FieldKey(ScopeKey(feature.GetString()!, api.GetProperty("operation").GetString()!, use), field.Code));
                }
            }
        }
        return options.ToArray();
    }

    public static bool Allows(JsonElement use, string field, string permission) =>
        use.GetProperty("fieldCeiling").TryGetProperty(field, out var access) &&
        access.GetProperty("permissions").EnumerateArray().Any(p => p.GetString() == permission);

    public static Dictionary<string, string[]> ReadOptions(IEnumerable<PermissionManifest> manifests)
    {
        var options = new Dictionary<string, string[]>();
        foreach (var module in manifests.Select(m => m.Effective()))
        foreach (var api in module.GetProperty("apis").EnumerateArray())
        foreach (var use in api.GetProperty("uses").EnumerateArray())
        {
            if (!use.TryGetProperty("contributingFeatures", out var features)) continue;
            foreach (var (code, classification, ceiling, mask) in Fields(module, use))
            {
                if (classification is not ("controlled" or "sensitive") || ceiling == "hidden") continue;
                var modes = new List<string> { "hidden" };
                if (mask != null && FieldMasks.Names.Contains(mask)) modes.Add("masked");
                if (ceiling == "plain") modes.Add("plain");
                foreach (var feature in features.EnumerateArray())
                {
                    var key = ScopeKey(feature.GetString()!, api.GetProperty("operation").GetString()!, use);
                    options[FieldKey(key, code)] = modes.ToArray();
                }
            }
        }
        return options;
    }

    public static IEnumerable<(string Code, string Classification, string Ceiling, string? Mask)> Fields(
        JsonElement module, JsonElement use)
    {
        var resource = module.GetProperty("resources").EnumerateArray().Single(r =>
            r.GetProperty("code").GetString() == use.GetProperty("resource").GetString());
        foreach (var field in resource.GetProperty("fields").EnumerateArray())
        {
            var code = field.GetProperty("code").GetString()!;
            if (!use.GetProperty("fieldCeiling").TryGetProperty(code, out var access)) continue;
            var mask = access.TryGetProperty("mask", out var rule) || field.TryGetProperty("mask", out rule)
                ? rule.GetString() : null;
            yield return (code, field.GetProperty("classification").GetString()!, access.GetProperty("read").GetString()!, mask);
        }
    }

    // A changed predicate can be incomparable with its predecessor. Require an independent
    // editor unless the candidate only removes grants or reduces a known read level.
    public bool MayExpand(string[] features, Dictionary<string, string> scopes, Dictionary<string, string> reads,
        string[] writes, string[] exports, string[] queries)
    {
        var current = ReadScopes();
        return features.Except(_features).Any() ||
            queries.Any(key => key == null || !current.ContainsKey(key)) ||
            exports.Any(key => current.GetValueOrDefault(key + "/export") != "export") ||
            writes.Any(key => current.GetValueOrDefault(key + "/write") != "write") ||
            scopes.Any(pair => current.GetValueOrDefault(pair.Key) != pair.Value) ||
            reads.Any(pair => pair.Value != "hidden" && current.GetValueOrDefault(pair.Key) != pair.Value &&
                !(pair.Value == "masked" && current.GetValueOrDefault(pair.Key) == "plain"));
    }

    public bool UsesResource(JsonElement manifest, string resource)
    {
        var settings = ReadScopes();
        foreach (var api in manifest.GetProperty("apis").EnumerateArray())
        foreach (var use in api.GetProperty("uses").EnumerateArray())
        {
            if (use.GetProperty("resource").GetString() != resource ||
                !use.TryGetProperty("contributingFeatures", out var contributors)) continue;
            var operation = api.GetProperty("operation").GetString()!;
            if (contributors.EnumerateArray().Any(feature => settings.ContainsKey(
                ScopeKey(feature.GetString()!, operation, use)))) return true;
        }
        return false;
    }

    public string Revision(List<PermissionManifest> manifests, IReadOnlyList<RowPolicy> policies)
    {
        var current = $"{PermissionManifest.CatalogRevision(manifests)}.{Version}";
        var referenced = ReadScopes().Values.ToHashSet(StringComparer.Ordinal);
        var policyVersion = policies.Where(p => referenced.Contains(p.Scope)).Sum(p => p.Version);
        return policyVersion == 0 ? current : $"{current}.{policyVersion}";
    }

    public RoleFeatures Draft() => (RoleFeatures)MemberwiseClone();

    public void Replace(List<PermissionManifest> manifests, string revision, string[]? features,
        Dictionary<string, string> scopes, string[]? machineSubjects, Dictionary<string, string>? reads,
        IReadOnlyList<RowPolicy> policies, string[]? writes = null, string[]? exports = null, string[]? queries = null)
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
        var settings = new Dictionary<string, string>(scopes);
        var options = ReadOptions(manifests);
        foreach (var (key, mode) in reads ?? [])
        {
            if (!options.TryGetValue(key, out var allowed) || !allowed.Contains(mode) ||
                !scopes.ContainsKey(key[..key.LastIndexOf('/')]))
                throw new BusinessException(IamErrorCodes.InvalidRequest);
            settings.Add(key, mode);
        }
        AddPermissions(writes, WriteOptions(manifests), "write");
        AddPermissions(exports, ExportOptions(manifests), "export");

        var permittedQueries = QueryOptions(manifests).ToHashSet(StringComparer.Ordinal);
        foreach (var key in queries ?? [])
        {
            if (!permittedQueries.Remove(key)) throw new BusinessException(IamErrorCodes.InvalidRequest);
            var field = key[..key.LastIndexOf('/')];
            if (!scopes.ContainsKey(field[..field.LastIndexOf('/')])) throw new BusinessException(IamErrorCodes.InvalidRequest);
            settings.Add(key, key[(field.Length + 1)..]);
        }

        void AddPermissions(string[]? selected, string[] availableKeys, string permission)
        {
            var permitted = availableKeys.ToHashSet(StringComparer.Ordinal);
            foreach (var key in selected ?? [])
            {
                if (!permitted.Remove(key) || !scopes.ContainsKey(key[..key.LastIndexOf('/')]))
                    throw new BusinessException(IamErrorCodes.InvalidRequest);
                settings.Add(key + "/" + permission, permission);
            }
        }

        _ranges = settings.Count == 0 ? null : JsonSerializer.Serialize(settings);
        _features = features.Distinct().Order(StringComparer.Ordinal).ToArray();
        _version = checked(_version + 1);
    }
}
