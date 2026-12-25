namespace Nexus.Iam.Roles;

public sealed class RoleFeaturesDto
{
    private readonly Dictionary<string, string> _scopes;
    private readonly Dictionary<string, string> _contributions;
    private readonly string _revision;
    private readonly RowPolicyDto[] _policies;
    private readonly string[] _machineSubjects;
    private readonly string[] _features;

    private readonly Dictionary<string, string> _available;
    private readonly FeatureApiDto[] _apis;

    public RoleFeaturesDto(string revision, string[] features, Dictionary<string, string> available, FeatureApiDto[] apis,
        Dictionary<string, string> scopes, Dictionary<string, string> contributions, string[] machineSubjects,
        RowPolicyDto[] policies)
    {
        _scopes = scopes;
        _contributions = contributions;
        _revision = revision;
        _policies = policies;
        _machineSubjects = machineSubjects ?? [];
        _features = features;
        _available = available;
        _apis = apis;
    }

    public Dictionary<string, string> Available { get { return _available; } }
    public FeatureApiDto[] Apis { get { return _apis; } }
    public Dictionary<string, string> Scopes { get { return _scopes; } }
    public Dictionary<string, string> Contributions { get { return _contributions; } }
    public string[] MachineSubjects { get { return _machineSubjects; } }
    public RowPolicyDto[] Policies { get { return _policies; } }
    public string Revision { get { return _revision; } }
    public string[] Features { get { return _features; } }
}
