namespace Nexus.File.Recognition;

public sealed class SchemeDraftDto
{
    private readonly Guid _schemeId;
    private readonly long _revision;
    private readonly string _name;
    private readonly IReadOnlyList<FilenameRuleDto> _rules;
    private readonly IReadOnlyList<string> _required;
    private readonly IReadOnlyList<string> _any;
    private readonly IReadOnlyList<string> _excluded;

    public SchemeDraftDto(
        Guid schemeId,
        long revision,
        string name,
        IReadOnlyList<FilenameRuleDto> rules,
        IReadOnlyList<string> required,
        IReadOnlyList<string> any,
        IReadOnlyList<string> excluded)
    {
        _schemeId = schemeId;
        _revision = revision;
        _name = name;
        _rules = rules;
        _required = required;
        _any = any;
        _excluded = excluded;
    }

    public Guid SchemeId
    {
        get { return _schemeId; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public string Name
    {
        get { return _name; }
    }

    public IReadOnlyList<FilenameRuleDto> Rules
    {
        get { return _rules; }
    }

    public IReadOnlyList<string> Required
    {
        get { return _required; }
    }

    public IReadOnlyList<string> Any
    {
        get { return _any; }
    }

    public IReadOnlyList<string> Excluded
    {
        get { return _excluded; }
    }
}
