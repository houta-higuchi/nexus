namespace Nexus.File.Files;

public sealed class SourceDto
{
    private readonly Guid _directoryId;
    private readonly string _directoryName;
    private readonly string _sourceType;
    private readonly Guid? _ruleId;

    public SourceDto(Guid directoryId, string directoryName, string sourceType, Guid? ruleId)
    {
        _directoryId = directoryId;
        _directoryName = directoryName;
        _sourceType = sourceType;
        _ruleId = ruleId;
    }

    public Guid DirectoryId
    {
        get { return _directoryId; }
    }

    public string DirectoryName
    {
        get { return _directoryName; }
    }

    public string SourceType
    {
        get { return _sourceType; }
    }

    public Guid? RuleId
    {
        get { return _ruleId; }
    }
}
