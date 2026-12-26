using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Manifests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class BatchOverrideInput
{
    private readonly string _revision;
    private readonly string[] _codes;
    private readonly string[]? _subjects;
    private readonly bool? _disabled;
    private readonly JsonElement _linkedFeatures;

    public BatchOverrideInput(string revision, string[] codes, string[]? subjects, bool? disabled,
        JsonElement linkedFeatures = default)
    {
        _revision = revision;
        _codes = codes;
        _subjects = subjects;
        _disabled = disabled;
        _linkedFeatures = linkedFeatures;
    }

    [Required]
    public string Revision { get { return _revision; } }
    [Required, MinLength(1), MaxLength(100)]
    public string[] Codes { get { return _codes; } }
    public string[]? Subjects { get { return _subjects; } }
    public bool? Disabled { get { return _disabled; } }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement LinkedFeatures { get { return _linkedFeatures; } }
}
