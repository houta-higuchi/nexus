using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.File.Tags;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class TagInput
{
    private readonly string _name;
    private string? _value;

    public TagInput(string name)
    {
        _name = name;
    }

    public static void ValidateItems(TagInput[]? tags)
    {
        if (tags?.Any(t => t == null || string.IsNullOrWhiteSpace(t.Name) || t.Name.Contains('\0') ||
            t.Value == "" || t.Value?.Contains('\0') == true) == true)
            throw new Volo.Abp.BusinessException(Errors.TagErrorCodes.Invalid);
    }

    public string Name
    {
        get { return _name; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Value
    {
        get { return _value; }
        init { _value = value ?? throw new JsonException(); }
    }
}
