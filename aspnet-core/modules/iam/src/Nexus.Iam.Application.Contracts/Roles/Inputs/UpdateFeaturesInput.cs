using System.Text.Json.Serialization;

namespace Nexus.Iam.Roles;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class UpdateFeaturesInput
{
    private readonly string[] _queries;
    public string[] Queries { get { return _queries; } }
    private readonly string[] _exports;
    public string[] Exports { get { return _exports; } }
    private readonly string[] _writes;
    public string[] Writes { get { return _writes; } }
    private readonly Dictionary<string, string> _reads;
    public Dictionary<string, string> Reads { get { return _reads; } }
    private readonly Dictionary<string, string> _scopes;
    private readonly string _revision;
    private readonly RowPolicyInput? _policy;
    private readonly string[] _machineSubjects;
    private readonly string[] _features;

    public UpdateFeaturesInput(string revision, string[] features, Dictionary<string, string>? scopes = null,
        string[]? machineSubjects = null, Dictionary<string, string>? reads = null, RowPolicyInput? policy = null,
        string[]? writes = null, string[]? exports = null, string[]? queries = null)
    {
        _queries = queries ?? [];
        _exports = exports ?? [];
        _writes = writes ?? [];
        _reads = reads ?? [];
        _scopes = scopes ?? [];
        _revision = revision;
        _policy = policy;
        _machineSubjects = machineSubjects ?? [];
        _features = features;
    }

    public Dictionary<string, string> Scopes { get { return _scopes; } }
    public string[] MachineSubjects { get { return _machineSubjects; } }
    public RowPolicyInput? Policy { get { return _policy; } }
    public string Revision { get { return _revision; } }
    public string[] Features { get { return _features; } }
}
