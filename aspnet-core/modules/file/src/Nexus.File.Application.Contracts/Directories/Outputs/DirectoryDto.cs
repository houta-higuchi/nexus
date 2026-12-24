namespace Nexus.File.Directories;

public sealed class DirectoryDto
{
    private readonly bool _isMaintained;
    private readonly bool _isRuleRoot;
    private readonly Guid _id;
    private readonly Guid? _parentId;
    private readonly string _name;
    private readonly string _creationSource;

    public DirectoryDto(Guid id, Guid? parentId, string name, string creationSource, bool isMaintained, bool isRuleRoot)
    {
        _id = id;
        _parentId = parentId;
        _name = name;
        _creationSource = creationSource;
        _isMaintained = isMaintained;
        _isRuleRoot = isRuleRoot;
    }

    public bool IsMaintained
    {
        get { return _isMaintained; }
    }

    public bool IsRuleRoot
    {
        get { return _isRuleRoot; }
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
