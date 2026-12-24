using System.Text.Json.Serialization;

namespace Nexus.File.Tags;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateTagValueInput
{
    private readonly bool? _isEnabled;

    public UpdateTagValueInput(bool? isEnabled)
    {
        _isEnabled = isEnabled;
    }

    public bool? IsEnabled
    {
        get { return _isEnabled; }
    }
}
