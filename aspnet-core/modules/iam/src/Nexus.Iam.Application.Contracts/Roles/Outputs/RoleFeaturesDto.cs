namespace Nexus.Iam.Roles;

public sealed class RoleFeaturesDto
{
    private readonly Dictionary<string, string[]> _businessOptions;
    public Dictionary<string, string[]> BusinessOptions { get { return _businessOptions; } }
    private readonly string[] _queries;
    public string[] Queries { get { return _queries; } }
    private readonly string[] _queryOptions;
    public string[] QueryOptions { get { return _queryOptions; } }
    private readonly string[] _exports;
    public string[] Exports { get { return _exports; } }
    private readonly string[] _exportOptions;
    public string[] ExportOptions { get { return _exportOptions; } }
    private readonly string[] _writes;
    public string[] Writes { get { return _writes; } }
    private readonly string[] _writeOptions;
    public string[] WriteOptions { get { return _writeOptions; } }
    private readonly Dictionary<string, string> _reads;
    public Dictionary<string, string> Reads { get { return _reads; } }
    private readonly Dictionary<string, string[]> _readOptions;
    public Dictionary<string, string[]> ReadOptions { get { return _readOptions; } }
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
        Dictionary<string, string> reads, Dictionary<string, string[]> readOptions, RowPolicyDto[] policies,
        string[] writes, string[] writeOptions, Dictionary<string, string[]> businessOptions,
        string[] exports, string[] exportOptions, string[] queries, string[] queryOptions)
    {
        _queries = queries;
        _queryOptions = queryOptions;
        _exports = exports;
        _exportOptions = exportOptions;
        _businessOptions = businessOptions;
        _writes = writes;
        _writeOptions = writeOptions;
        _reads = reads;
        _readOptions = readOptions;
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
