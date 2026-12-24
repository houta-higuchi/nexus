using Nexus.File.Tags;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class CorrectUploadInput
{
    private TagInput[]? _tags;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TagInput[]? Tags
    {
        get { return _tags; }
        init { _tags = value ?? throw new JsonException(); }
    }

    private JsonElement _directoryId;
    private int? _baseVersion;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement DirectoryId
    {
        get { return _directoryId; }
        init { _directoryId = value; }
    }

    private readonly JsonElement _fileName;
    private readonly JsonElement _description;
    private readonly JsonElement _properties;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? BaseVersion
    {
        get { return _baseVersion; }
        init { _baseVersion = value ?? throw new JsonException(); }
    }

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
