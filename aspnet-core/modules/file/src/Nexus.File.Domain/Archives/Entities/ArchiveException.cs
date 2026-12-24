using Volo.Abp.Domain.Entities;

namespace Nexus.File.Archives;

public class ArchiveException : Entity
{
    private Guid _ruleId;
    private Guid _fileId;
    private long _revision;
    private long _tagRevision;
    private string _error = null!;
    private Guid _taskId;

    private ArchiveException()
    {
    }

    public ArchiveException(Guid ruleId, Guid fileId, long revision, long tagRevision, string error, Guid taskId)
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
        private set { _ruleId = value; }
    }

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public long Revision
    {
        get { return _revision; }
        private set { _revision = value; }
    }

    public long TagRevision
    {
        get { return _tagRevision; }
        private set { _tagRevision = value; }
    }

    public string Error
    {
        get { return _error; }
        private set { _error = value; }
    }

    public Guid TaskId
    {
        get { return _taskId; }
        private set { _taskId = value; }
    }

    public override object[] GetKeys() => [RuleId, FileId];
}
