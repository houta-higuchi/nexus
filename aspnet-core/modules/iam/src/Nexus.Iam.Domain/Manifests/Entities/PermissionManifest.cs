using System.Text.Json;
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

    private PermissionManifest(string application, string module, string moduleVersion, long revision, string content)
    {
        _application = application;
        _module = module;
        _moduleVersion = moduleVersion;
        _revision = revision;
        _content = content;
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

    public static string CatalogRevision(IEnumerable<PermissionManifest> active) =>
        active.Any() ? $"r{active.Max(x => x.Revision)}" : "0";

    public static PermissionManifest Publish(string application, string module, JsonElement manifest,
        IReadOnlyList<PermissionManifest> active, out bool replay)
    {
        ManifestPolicy.Validate(manifest);
        var current = active.SingleOrDefault(x => x.Module == module);
        replay = current != null && JsonElement.DeepEquals(current.Read(), manifest);
        if (replay) return current!;

        // Upgrades require the separate compatibility review. A fresh module cannot take over existing codes.
        if (current != null || manifest.GetProperty("baseRevision").GetString() != CatalogRevision(active))
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        foreach (var existing in active)
        {
            var other = existing.Read();
            foreach (var group in new[] { "features", "resources", "apis" })
            {
                var keys = other.GetProperty(group).EnumerateArray().Select(x => x.GetProperty("code").GetString()).ToHashSet();
                if (manifest.GetProperty(group).EnumerateArray().Any(x => keys.Contains(x.GetProperty("code").GetString())))
                    throw new BusinessException(IamErrorCodes.DuplicateRecord);
            }
        }
        var revision = active.Count == 0 ? 1 : checked(active.Max(x => x.Revision) + 1);
        return new PermissionManifest(application, module, manifest.GetProperty("moduleVersion").GetString()!,
            revision, manifest.GetRawText());
    }

    public JsonElement Read() => JsonSerializer.Deserialize<JsonElement>(Content);

    public static bool Contains(JsonElement manifest, string code) =>
        new[] { "features", "resources", "apis" }.Any(group =>
            manifest.GetProperty(group).EnumerateArray().Any(item => item.GetProperty("code").GetString() == code));
}
