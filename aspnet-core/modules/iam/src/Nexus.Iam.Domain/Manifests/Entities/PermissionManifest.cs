using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Manifests;

public sealed class PermissionManifest
{
    private readonly string _application;
    private readonly string _module;
    private readonly string _moduleVersion;
    private readonly long _revision;
    private readonly string _content;
    private readonly string? _overrides;
    private readonly string[]? _retired;
    private readonly bool _administrative;

    private PermissionManifest(string application, string module, string moduleVersion, long revision, string content,
        string? overrides, string[]? retired, bool administrative)
    {
        _application = application;
        _module = module;
        _moduleVersion = moduleVersion;
        _revision = revision;
        _content = content;
        _overrides = overrides;
        _retired = retired;
        _administrative = administrative;
    }

    public string Application
    {
        get { return _application; }
    }

    public string Module
    {
        get { return _module; }
    }

    public string ModuleVersion
    {
        get { return _moduleVersion; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public string Content
    {
        get { return _content; }
    }

    public string? Overrides
    {
        get { return _overrides; }
    }

    public string[]? Retired
    {
        get { return _retired; }
    }

    public bool Administrative
    {
        get { return _administrative; }
    }

    public static void ValidateRoutes(IEnumerable<JsonElement> modules) => ManifestRoute.Check(modules);

    public static string CatalogRevision(IEnumerable<PermissionManifest> active) =>
        active.Any() ? $"r{active.Max(x => x.Revision)}" : "0";

    public static async Task<PermissionManifest> PublishAsync(string application, string module, JsonElement manifest,
        IReadOnlyList<PermissionManifest> active, IManifestRepository repository, CancellationToken ct)
    {
        ManifestPolicy.Validate(manifest, application, module, active.Any(x => x.Module == module));
        var version = manifest.GetProperty("moduleVersion").GetString()!;
        var previous = await repository.PublishedAsync(application, module, version, ct);
        if (previous != null)
        {
            if (JsonElement.DeepEquals(previous.Read(), manifest)) return previous;
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        }
        if (manifest.GetProperty("baseRevision").GetString() != CatalogRevision(active))
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        var review = ManifestUpgrade.Review(manifest, module, active);
        var revision = active.Count == 0 ? 1 : checked(active.Max(x => x.Revision) + 1);
        return new PermissionManifest(application, module, version,
            revision, manifest.GetRawText(), review.Overrides, review.Retired, false);
    }

    public JsonElement Read() => JsonSerializer.Deserialize<JsonElement>(Content);

    public static bool Contains(JsonElement manifest, string code) =>
        new[] { "features", "resources", "apis" }.Any(group =>
            manifest.GetProperty(group).EnumerateArray().Any(item => item.GetProperty("code").GetString() == code));

    public JsonElement Effective()
    {
        if (Overrides == null) return Read();
        var effective = JsonNode.Parse(Content)!;
        var overrides = JsonNode.Parse(Overrides)!;
        foreach (var api in effective["apis"]!.AsArray())
        {
            var code = api!["code"]!.GetValue<string>();
            if (overrides[code] is not JsonObject changes) continue;
            foreach (var (key, value) in changes) api[key] = value?.DeepClone();
        }
        return JsonSerializer.SerializeToElement(effective);
    }

    public PermissionManifest Override(string[] codes, string[]? subjects, bool? disabled, long revision,
        JsonElement linkedFeatures, bool resetSubjects = false)
    {
        if (codes is not { Length: > 0 and <= 100 } || codes.Any(string.IsNullOrWhiteSpace) ||
            codes.Distinct().Count() != codes.Length ||
            disabled == null && subjects == null && linkedFeatures.ValueKind == JsonValueKind.Undefined)
            throw new BusinessException(IamErrorCodes.InvalidRequest);

        var apis = Read().GetProperty("apis").EnumerateArray().ToDictionary(x => x.GetProperty("code").GetString()!);
        var overrides = JsonNode.Parse(Overrides ?? "{}")!.AsObject();
        foreach (var code in codes)
        {
            if (!apis.TryGetValue(code, out var api)) throw new BusinessException(IamErrorCodes.Missing);
            var change = overrides[code]?.AsObject() ?? new JsonObject();
            if (disabled == true) change["enabled"] = false;
            if (disabled == false) change.Remove("enabled");
            if (resetSubjects) change.Remove("subjects");
            if (subjects != null)
            {
                var declared = ManifestUpgrade.Subjects(api);
                if (subjects.Length == 0 || subjects.Distinct().Count() != subjects.Length || !subjects.All(declared.Contains))
                    throw new BusinessException(IamErrorCodes.InvalidRequest);
                change["subjects"] = JsonSerializer.SerializeToNode(subjects);
            }
            if (linkedFeatures.ValueKind == JsonValueKind.Null) change.Remove("linkedFeatures");
            else if (linkedFeatures.ValueKind != JsonValueKind.Undefined)
            {
                if (api.GetProperty("mode").GetString() != "feature")
                    throw new BusinessException(IamErrorCodes.InvalidRequest);
                change["linkedFeatures"] = JsonSerializer.SerializeToNode(linkedFeatures);
            }
            if (change.Count == 0) overrides.Remove(code);
            else if (change.Parent == null) overrides[code] = change;
        }
        var next = new PermissionManifest(Application, Module, ModuleVersion, revision, Content, overrides.ToJsonString(), Retired, true);
        ManifestPolicy.Validate(next.Effective(), Application, Module);
        return next;
    }
}
