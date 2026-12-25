using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Organizations;

public sealed class SetPositionRolesInput
{
    private readonly int _version;
    private readonly Guid[] _roleIds;

    public SetPositionRolesInput(int version, Guid[] roleIds)
    {
        _version = version;
        _roleIds = roleIds;
    }

    [Range(1, int.MaxValue)]
    public int Version { get { return _version; } }

    [Required, MaxLength(200)]
    public Guid[] RoleIds { get { return _roleIds; } }
}
