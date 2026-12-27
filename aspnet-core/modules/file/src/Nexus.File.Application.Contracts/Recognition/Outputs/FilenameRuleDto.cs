namespace Nexus.File.Recognition;

public sealed class FilenameRuleDto
{
    private readonly Guid _tagId;
    private readonly string _pattern;

    public FilenameRuleDto(
        Guid tagId,
        string pattern)
    {
        _tagId = tagId;
        _pattern = pattern;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public string Pattern
    {
        get { return _pattern; }
    }
}
