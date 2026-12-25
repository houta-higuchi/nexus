using System.Text.Json;

namespace Nexus.Iam.Roles;

public sealed class FeatureApiDto
{
    private readonly string _code;
    private readonly string _name;
    private readonly bool _enabled;
    private readonly JsonElement _linkedFeatures;
    private readonly JsonElement? _requiredFeatures;
    private readonly string[] _permissions;

    public FeatureApiDto(string code, string name, bool enabled, JsonElement linkedFeatures,
        JsonElement? requiredFeatures, string[] permissions)
    {
        _code = code;
        _name = name;
        _enabled = enabled;
        _linkedFeatures = linkedFeatures;
        _requiredFeatures = requiredFeatures;
        _permissions = permissions;
    }

    public string Code { get { return _code; } }
    public string Name { get { return _name; } }
    public bool Enabled { get { return _enabled; } }
    public JsonElement LinkedFeatures { get { return _linkedFeatures; } }
    public JsonElement? RequiredFeatures { get { return _requiredFeatures; } }
    public string[] Permissions { get { return _permissions; } }
}
