using Volo.Abp.Domain.Entities;

namespace Nexus.File.Files;

public class FileOperationLog : Entity<Guid>
{
    private Guid _fileId;
    private DateTime _occurredAt;
    private Guid? _actorId;
    private string _operation;
    private Guid? _relatedId;
    private Guid? _sourceId;
    private string? _name;

    private FileOperationLog()
    {
        _operation = null!;
    }

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public DateTime OccurredAt
    {
        get { return _occurredAt; }
        private set { _occurredAt = value; }
    }

    public Guid? ActorId
    {
        get { return _actorId; }
        private set { _actorId = value; }
    }

    public string Operation
    {
        get { return _operation; }
        private set { _operation = value; }
    }

    public Guid? RelatedId
    {
        get { return _relatedId; }
        private set { _relatedId = value; }
    }

    public Guid? SourceId
    {
        get { return _sourceId; }
        private set { _sourceId = value; }
    }

    public string? Name
    {
        get { return _name; }
        private set { _name = value; }
    }
}
