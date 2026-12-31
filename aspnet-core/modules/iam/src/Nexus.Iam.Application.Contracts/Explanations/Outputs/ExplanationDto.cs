namespace Nexus.Iam.Explanations;

public sealed class ExplanationDto
{
    private readonly string _outcome;
    private readonly string _revision;
    private readonly List<ExplanationReasonDto> _reasons;
    private readonly Dictionary<string, string> _fields;

    private readonly string[] _writableFields;
    private readonly Dictionary<string, string[]> _queryFields;

    public ExplanationDto(string outcome, string revision, List<ExplanationReasonDto> reasons,
        Dictionary<string, string> fields, string[]? writableFields = null,
        Dictionary<string, string[]>? queryFields = null)
    {
        _outcome = outcome;
        _revision = revision;
        _reasons = reasons;
        _fields = fields;
        _queryFields = queryFields ?? [];
        _writableFields = writableFields ?? [];
    }

    public Dictionary<string, string[]> QueryFields { get { return _queryFields; } }
    public string[] WritableFields { get { return _writableFields; } }
    public string Outcome { get { return _outcome; } }
    public string Revision { get { return _revision; } }
    public List<ExplanationReasonDto> Reasons { get { return _reasons; } }
    public Dictionary<string, string> Fields { get { return _fields; } }
}
