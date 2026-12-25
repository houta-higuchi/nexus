using System.Text.Json.Serialization;

namespace Nexus.Iam.Manifests;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class OverrideManifestInput
{
    private readonly string _revision;
    private readonly string[]? _subjects;
    private readonly bool _disabled;

    public OverrideManifestInput(string revision, string[]? subjects, bool disabled)
    {
        _revision = revision;
        _subjects = subjects;
        _disabled = disabled;
    }

    public string Revision
    {
        get { return _revision; }
    }

    public string[]? Subjects
    {
        get { return _subjects; }
    }

    [JsonRequired]
    public bool Disabled
    {
        get { return _disabled; }
        init { _disabled = value; }
    }
}
