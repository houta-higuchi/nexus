using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Organizations;

public sealed class CreatePositionInput
{
    private readonly Guid _organizationId;
    private readonly string _name;
    private readonly Guid[] _roleIds;

    public CreatePositionInput(Guid organizationId, string name, Guid[] roleIds)
    {
        _organizationId = organizationId;
        _name = name;
        _roleIds = roleIds;
    }

    public Guid OrganizationId { get { return _organizationId; } }

    [Required, StringLength(100)]
    public string Name { get { return _name; } }

    [Required, MaxLength(200)]
    public Guid[] RoleIds { get { return _roleIds; } }
}
