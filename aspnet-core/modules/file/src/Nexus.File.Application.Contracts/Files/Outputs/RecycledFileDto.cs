namespace Nexus.File.Files;

public sealed class RecycledFileDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly DateTime _deletedAt;
    private readonly Guid? _deleterId;
    private readonly int _version;

    public RecycledFileDto(Guid id, string name, DateTime deletedAt, Guid? deleterId, int version)
    {
        _id = id;
        _name = name;
        _deletedAt = deletedAt;
        _deleterId = deleterId;
        _version = version;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public DateTime DeletedAt
    {
        get { return _deletedAt; }
    }

    public Guid? DeleterId
    {
        get { return _deleterId; }
    }

    public int Version
    {
        get { return _version; }
    }
}
