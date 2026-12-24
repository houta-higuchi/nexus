namespace Nexus.File.Directories;

public sealed class DirectoryDto
{
    private readonly Guid _id;
    private readonly Guid? _parentId;
    private readonly string _name;
    private readonly string _creationSource;

    public DirectoryDto(Guid id, Guid? parentId, string name, string creationSource)
    {
        _id = id;
        _parentId = parentId;
        _name = name;
        _creationSource = creationSource;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public Guid? ParentId
    {
        get { return _parentId; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string CreationSource
    {
        get { return _creationSource; }
    }
}
