namespace Nexus.Iam.Authorization;

public sealed class GrantComparisonRow
{
    private readonly string _operation;
    private readonly string? _api;
    private readonly string[] _required;
    private readonly bool _legacy;
    private readonly bool? _candidate;
    private readonly GrantDifference _difference;
    private readonly bool _scopePending;
    private readonly string? _review;

    internal GrantComparisonRow(string operation, string? api, string[] required, bool legacy, bool? candidate,
        bool scopePending = false, string? review = null, bool unavailable = false)
    {
        _operation = operation;
        _api = api;
        _required = required;
        _legacy = legacy;
        _scopePending = scopePending;
        _candidate = scopePending ? null : candidate;
        _review = legacy && candidate == false ? review : null;
        _difference = (legacy, candidate) switch
        {
            (_, null) => unavailable ? GrantDifference.Unavailable : GrantDifference.Unmapped,
            (false, true) => GrantDifference.Expanded,
            (true, true) when scopePending => GrantDifference.UnresolvedScope,
            (true, false) when _review != null => GrantDifference.ConfirmedRestriction,
            (true, false) => GrantDifference.Restricted,
            _ => GrantDifference.Equivalent
        };
    }

    public string? Review { get { return _review; } }
    public string Operation { get { return _operation; } }
    public string? Api { get { return _api; } }
    public IReadOnlyList<string> Required { get { return _required; } }
    public bool Legacy { get { return _legacy; } }
    public bool? Candidate { get { return _candidate; } }
    public bool ScopePending { get { return _scopePending; } }
    public GrantDifference Difference { get { return _difference; } }
}
