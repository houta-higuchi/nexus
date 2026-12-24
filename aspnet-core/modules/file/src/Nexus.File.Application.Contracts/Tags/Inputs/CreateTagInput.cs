using System.Text.Json.Serialization;

namespace Nexus.File.Tags;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CreateTagInput
{
    private readonly string _name;
    private readonly string _type;

    public CreateTagInput(string name, string type)
    {
        _name = name;
        _type = type;
    }

    public string Name
    {
        get { return _name; }
    }

    public string Type
    {
        get { return _type; }
    }
}
