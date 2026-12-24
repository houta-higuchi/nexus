using System.Text.Json.Serialization;

namespace Nexus.File.Tags;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateTagValueInput
{
    private readonly string _value;

    public CreateTagValueInput(string value)
    {
        _value = value;
    }

    public string Value
    {
        get { return _value; }
    }
}
