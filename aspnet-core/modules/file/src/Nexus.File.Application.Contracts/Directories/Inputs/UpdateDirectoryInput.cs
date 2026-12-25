namespace Nexus.File.Directories;

public sealed class UpdateDirectoryInput
{
    private readonly string _name;
    private readonly Guid? _parentId;

    public UpdateDirectoryInput(string name, Guid? parentId)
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
