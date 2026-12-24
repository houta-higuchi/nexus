using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class NewFileInput
{
    private readonly string? _fileName;
    private readonly string? _description;
    private readonly JsonElement? _properties;

    public NewFileInput(string? fileName, string? description, JsonElement? properties)
    {
        _fileName = fileName;
        _description = description;
        _properties = properties;
    }

    public string? FileName
    {
        get { return _fileName; }
    }

    public string? Description
    {
        get { return _description; }
    }

    public JsonElement? Properties
    {
        get { return _properties; }
    }
}
