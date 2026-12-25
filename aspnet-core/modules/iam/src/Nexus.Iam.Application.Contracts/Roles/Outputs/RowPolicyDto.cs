using System.Text.Json;

namespace Nexus.Iam.Roles;

public sealed class RowPolicyDto
{
    private readonly string _name;
    private readonly long _version;
    private readonly JsonElement _condition;

    public RowPolicyDto(string name, long version, JsonElement condition)
    {
        _name = name;
        _version = version;
        _condition = condition;
    }

    public string Name { get { return _name; } }
    public long Version { get { return _version; } }
    public JsonElement Condition { get { return _condition; } }
}
