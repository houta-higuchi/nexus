using System.Text.Json.Serialization;

namespace Nexus.Iam.Roles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateFeaturesInput
{
    private readonly Dictionary<string, string> _reads;
    public Dictionary<string, string> Reads { get { return _reads; } }
    private readonly Dictionary<string, string> _scopes;
    private readonly string _revision;
    private readonly string[] _machineSubjects;
    private readonly string[] _features;

    public UpdateFeaturesInput(string revision, string[] features, Dictionary<string, string>? scopes = null,
        string[]? machineSubjects = null, Dictionary<string, string>? reads = null)
    {
        _reads = reads ?? [];
        _scopes = scopes ?? [];
        _revision = revision;
        _machineSubjects = machineSubjects ?? [];
        _features = features;
    }

    public Dictionary<string, string> Scopes { get { return _scopes; } }
    public string[] MachineSubjects { get { return _machineSubjects; } }
    public string Revision { get { return _revision; } }
    public string[] Features { get { return _features; } }
}
