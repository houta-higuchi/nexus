using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CorrectUploadInput
{
    private readonly JsonElement _fileName;
    private readonly JsonElement _description;
    private readonly JsonElement _properties;

    public CorrectUploadInput(JsonElement fileName, JsonElement description, JsonElement properties)
    {
        _fileName = fileName;
        _description = description;
        _properties = properties;
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement FileName
    {
        get { return _fileName; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Description
    {
        get { return _description; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement Properties
    {
        get { return _properties; }
    }
}
