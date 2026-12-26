namespace Nexus.Iam.Explanations;

public sealed class ExplanationReasonDto
{
    private readonly string _stage;
    private readonly string _code;
    private readonly string? _assignment;
    private readonly string? _feature;
    private readonly Guid? _organization;
    private readonly string? _rule;
    private readonly string? _source;

    public ExplanationReasonDto(string stage, string code, string? assignment = null, string? feature = null,
        Guid? organization = null, string? rule = null, string? source = null)
    {
        _stage = stage;
        _code = code;
        _assignment = assignment;
        _feature = feature;
        _organization = organization;
        _rule = rule;
        _source = source;
    }

    public string Stage { get { return _stage; } }
    public string Code { get { return _code; } }
    public string? Assignment { get { return _assignment; } }
    public string? Feature { get { return _feature; } }
    public Guid? Organization { get { return _organization; } }
    public string? Rule { get { return _rule; } }
    public string? Source { get { return _source; } }
}
