namespace Nexus.File.Files;

public sealed class FileOperationDto
{
    private readonly Guid _fileId;
    private readonly Guid _id;
    private readonly DateTime _occurredAt;
    private readonly Guid? _actorId;
    private readonly string _operation;
    private readonly Guid? _relatedId;
    private readonly Guid? _sourceId;
    private readonly string? _name;

    public FileOperationDto(Guid id, Guid fileId, DateTime occurredAt, Guid? actorId, string operation, Guid? relatedId, Guid? sourceId, string? name)
    {
        _id = id;
        _fileId = fileId;
        _occurredAt = occurredAt;
        _actorId = actorId;
        _operation = operation;
        _relatedId = relatedId;
        _sourceId = sourceId;
        _name = name;
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public Guid Id
    {
        get { return _id; }
    }

    public DateTime OccurredAt
    {
        get { return _occurredAt; }
    }

    public Guid? ActorId
    {
        get { return _actorId; }
    }

    public string Operation
    {
        get { return _operation; }
    }

    public Guid? RelatedId
    {
        get { return _relatedId; }
    }

    public Guid? SourceId
    {
        get { return _sourceId; }
    }

    public string? Name
    {
        get { return _name; }
    }
}
