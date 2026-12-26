namespace Nexus.Iam.Organizations;

public sealed class PositionDto
{
    private readonly Guid _id;
    private readonly Guid _organizationId;
    private readonly string _name;
    private readonly Guid[] _roleIds;
    private readonly bool _enabled;
    private readonly int _version;

    public PositionDto(Guid id, Guid organizationId, string name, Guid[] roleIds, bool enabled, int version)
    {
        _id = id;
        _organizationId = organizationId;
        _name = name;
        _roleIds = roleIds;
        _enabled = enabled;
        _version = version;
    }

    public Guid Id { get { return _id; } }

    public Guid OrganizationId { get { return _organizationId; } }

    public string Name { get { return _name; } }

    public Guid[] RoleIds { get { return _roleIds; } }

    public bool Enabled { get { return _enabled; } }

    public int Version { get { return _version; } }
}
