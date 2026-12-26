using System.Text.Json;

namespace Nexus.Iam.Manifests;

public sealed class ManifestCatalogDto
{
    private readonly string _application;
    private readonly string _module;
    private readonly string _revision;
    private readonly JsonElement _manifest;
    private readonly JsonElement _overrides;
    private readonly string? _conflict;

    public ManifestCatalogDto(string application, string module, string revision, JsonElement manifest,
        JsonElement overrides, string? conflict = null)
    {
        _application = application;
        _module = module;
        _revision = revision;
        _manifest = manifest;
        _overrides = overrides;
        _conflict = conflict;
    }

    public string Application
    {
        get { return _application; }
    }

    public string Module
    {
        get { return _module; }
    }

    public string Revision
    {
        get { return _revision; }
    }

    public JsonElement Manifest
    {
        get { return _manifest; }
    }

    public JsonElement Overrides
    {
        get { return _overrides; }
    }

    public string? Conflict
    {
        get { return _conflict; }
    }
}
