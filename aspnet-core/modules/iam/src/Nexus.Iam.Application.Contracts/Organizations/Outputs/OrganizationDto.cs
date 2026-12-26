namespace Nexus.Iam.Organizations;

public sealed class OrganizationDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string _kind;
    private readonly Guid? _parentId;
    private readonly bool _enabled;
    private readonly int _version;

    public OrganizationDto(Guid id, string name, string kind, Guid? parentId, bool enabled, int version)
    {
        _id = id;
        _name = name;
        _kind = kind;
        _parentId = parentId;
        _enabled = enabled;
        _version = version;
    }

    public Guid Id { get { return _id; } }

    public string Name { get { return _name; } }

    public string Kind { get { return _kind; } }

    public Guid? ParentId { get { return _parentId; } }

    public bool Enabled { get { return _enabled; } }

    public int Version { get { return _version; } }
}
