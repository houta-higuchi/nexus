using System.Text.Json.Serialization;

namespace Nexus.File.Tags;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateTagInput
{
    private readonly string? _name;
    private readonly bool? _isEnabled;

    public UpdateTagInput(string? name, bool? isEnabled)
    {
        _name = name;
        _isEnabled = isEnabled;
    }

    public string? Name
    {
        get { return _name; }
    }

    public bool? IsEnabled
    {
        get { return _isEnabled; }
    }
}
