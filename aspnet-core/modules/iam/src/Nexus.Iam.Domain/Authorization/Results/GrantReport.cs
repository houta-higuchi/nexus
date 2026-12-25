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

    // Offline release check only. Replay for every affected subject before switching or rolling back.
    public bool CanSwitch(Guid userId, string application, string module, long revision,
        string operation, string api, GrantReview? scope = null)
    {
        if (UserId != userId || Application != application || Module != module || Revision != revision ||
            string.IsNullOrWhiteSpace(ModuleVersion) || string.IsNullOrWhiteSpace(api)) return false;
        var admission = Rows.SingleOrDefault(row => row.Operation == application + ApplicationGrants.AccessSuffix);
        if (admission?.Difference != GrantDifference.Equivalent) return false;
        var entry = Rows.SingleOrDefault(row => row.Operation == operation);
        if (entry == null || entry.Api != api || entry.Required.Count == 0) return false;
        return entry.Difference switch
        {
            GrantDifference.Equivalent or GrantDifference.ConfirmedRestriction => true,
            GrantDifference.UnresolvedScope => scope?.Match(userId, application, module, revision, operation) != null,
            _ => false
        };
    }
}
