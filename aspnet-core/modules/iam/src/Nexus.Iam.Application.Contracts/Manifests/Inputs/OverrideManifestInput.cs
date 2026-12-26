using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Manifests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OverrideManifestInput
{
    private readonly string _revision;
    private readonly string[]? _subjects;
    private readonly bool _disabled;
    private readonly JsonElement _linkedFeatures;

    public OverrideManifestInput(string revision, string[]? subjects, bool disabled, JsonElement linkedFeatures = default)
    {
        _revision = revision;
        _subjects = subjects;
        _disabled = disabled;
        _linkedFeatures = linkedFeatures;
    }

    public string Revision
    {
        get { return _revision; }
    }

    public string[]? Subjects
    {
        get { return _subjects; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public JsonElement LinkedFeatures
    {
        get { return _linkedFeatures; }
    }

    [JsonRequired]
    public bool Disabled
    {
        get { return _disabled; }
        init { _disabled = value; }
    }
}
