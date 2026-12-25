namespace Nexus.Iam.Roles;

public sealed class ScopedRoleDto
{
    private readonly Guid _id;
    private readonly Guid _organizationId;
    private readonly Guid _roleId;
    private readonly string _reason;

    public ScopedRoleDto(Guid id, Guid organizationId, Guid roleId, string reason)
    {
        _id = id;
        _organizationId = organizationId;
        _roleId = roleId;
        _reason = reason;
    }

    public Guid Id { get { return _id; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid RoleId { get { return _roleId; } }
    public string Reason { get { return _reason; } }
}
