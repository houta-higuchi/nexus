namespace Nexus.Iam.Authorization;

public sealed class GrantReport
{
    private readonly Guid _userId;
    private readonly Guid[] _roles;
    private readonly string _application;
    private readonly string _module;
    private readonly string? _moduleVersion;
    private readonly long _revision;
    private readonly List<GrantComparisonRow> _rows;

    internal GrantReport(Guid userId, Guid[] roles, string application, string module, long revision,
        string? moduleVersion, List<GrantComparisonRow> rows)
    {
        _userId = userId;
        _roles = roles;
        _application = application;
        _module = module;
        _moduleVersion = moduleVersion;
        _revision = revision;
        _rows = rows;
    }

    public Guid UserId { get { return _userId; } }
    public IReadOnlyList<Guid> Roles { get { return _roles; } }
    public string Application { get { return _application; } }
    public string Module { get { return _module; } }
    public string? ModuleVersion { get { return _moduleVersion; } }
    public long Revision { get { return _revision; } }
    public IReadOnlyList<GrantComparisonRow> Rows { get { return _rows; } }
}
