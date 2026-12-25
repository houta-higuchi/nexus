using System.Text.Json;

namespace Nexus.Iam.Manifests;

public sealed class ManifestCatalogDto
{
    private readonly string _application;
    private readonly string _module;
    private readonly string _revision;
    private readonly JsonElement _manifest;

    public ManifestCatalogDto(string application, string module, string revision, JsonElement manifest)
    {
        _application = application;
        _module = module;
        _revision = revision;
        _manifest = manifest;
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
}
