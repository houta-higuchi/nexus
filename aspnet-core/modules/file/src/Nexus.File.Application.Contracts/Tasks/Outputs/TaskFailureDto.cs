namespace Nexus.File.Tasks;

public sealed class TaskFailureDto
{
    private readonly Guid _fileId;
    private readonly string _error;
    private readonly Guid? _ruleId;

    public TaskFailureDto(Guid fileId, string error, Guid? ruleId)
    {
        _fileId = fileId;
        _error = error;
        _ruleId = ruleId;
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public string Error
    {
        get { return _error; }
    }

    public Guid? RuleId
    {
        get { return _ruleId; }
    }
}
