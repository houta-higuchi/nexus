using System.Text.Json.Serialization;

namespace Nexus.Iam.Roles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateFeaturesInput
{
    private readonly string _revision;
    private readonly string[] _features;

    public UpdateFeaturesInput(string revision, string[] features)
    {
        _revision = revision;
        _features = features;
    }

    public string Revision { get { return _revision; } }
    public string[] Features { get { return _features; } }
}
