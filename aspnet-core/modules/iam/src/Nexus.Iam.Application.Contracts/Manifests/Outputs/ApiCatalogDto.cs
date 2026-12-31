using System.Text.Json;

namespace Nexus.Iam.Manifests;

public sealed class ApiCatalogDto
{
    private readonly string _revision;
    private readonly string _moduleVersion;
    private readonly JsonElement _apis;
    private readonly Dictionary<string, string[]> _roles;
    private readonly Dictionary<string, string> _features;
    private readonly Dictionary<string, string[]> _declaredSubjects;

    public ApiCatalogDto(string revision, string moduleVersion, JsonElement apis,
        Dictionary<string, string[]> roles, Dictionary<string, string> features,
        Dictionary<string, string[]> declaredSubjects)
    {
        _revision = revision;
        _moduleVersion = moduleVersion;
        _apis = apis;
        _roles = roles;
        _features = features;
        _declaredSubjects = declaredSubjects;
    }

    public string Revision { get { return _revision; } }
    public string ModuleVersion { get { return _moduleVersion; } }
    public JsonElement Apis { get { return _apis; } }
    public Dictionary<string, string[]> Roles { get { return _roles; } }
    public Dictionary<string, string> Features { get { return _features; } }
    public Dictionary<string, string[]> DeclaredSubjects { get { return _declaredSubjects; } }
}
