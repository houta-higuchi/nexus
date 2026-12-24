namespace Nexus.File.Archives;

public sealed class ArchiveExceptionDto
{
    private readonly Guid _ruleId;
    private readonly Guid _fileId;
    private readonly long _revision;
    private readonly long _tagRevision;
    private readonly string _error;
    private readonly Guid _taskId;

    public ArchiveExceptionDto(Guid ruleId, Guid fileId, long revision, long tagRevision, string error, Guid taskId)
    {
        _ruleId = ruleId;
        _fileId = fileId;
        _revision = revision;
        _tagRevision = tagRevision;
        _error = error;
        _taskId = taskId;
    }

    public Guid RuleId
    {
        get { return _ruleId; }
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public long Revision
    {
        get { return _revision; }
    }

    public long TagRevision
    {
        get { return _tagRevision; }
    }

    public string Error
    {
        get { return _error; }
    }

    public Guid TaskId
    {
        get { return _taskId; }
    }
}
