namespace Nexus.File.Archives;

public sealed class ArchiveRuleDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly Guid _rootDirectoryId;
    private readonly Guid[] _tagIds;
    private readonly bool _isEnabled;
    private readonly long _revision;

    public ArchiveRuleDto(Guid id, string name, Guid rootDirectoryId, Guid[] tagIds, bool isEnabled, long revision)
    {
        _id = id;
        _name = name;
        _rootDirectoryId = rootDirectoryId;
        _tagIds = tagIds;
        _isEnabled = isEnabled;
        _revision = revision;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public Guid RootDirectoryId
    {
        get { return _rootDirectoryId; }
    }

    public Guid[] TagIds
    {
        get { return _tagIds; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
    }

    public long Revision
    {
        get { return _revision; }
    }
}
