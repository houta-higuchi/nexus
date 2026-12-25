namespace Nexus.File.Directories;

public sealed class CreateDirectoryInput
{
    private readonly string _name;
    private readonly Guid? _parentId;

    public CreateDirectoryInput(string name, Guid? parentId)
    {
        _name = name;
        _parentId = parentId;
    }

    public string Name
    {
        get { return _name; }
    }

    public Guid? ParentId
    {
        get { return _parentId; }
    }
}
