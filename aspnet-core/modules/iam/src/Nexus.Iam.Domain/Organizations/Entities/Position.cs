using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public sealed class Position
{
    private readonly Guid _id;
    private readonly Guid _organizationId;
    private readonly string _name;
    private Guid[] _roleIds;
    private bool _enabled = true;
    private int _version = 1;

    public Position(Guid id, Guid organizationId, string name, Guid[] roleIds)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 100)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _id = id;
        _organizationId = organizationId;
        _name = name.Trim();
        _roleIds = roleIds.Distinct().ToArray();
    }

    public Guid Id { get { return _id; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public string Name { get { return _name; } }
    public Guid[] RoleIds { get { return [.. _roleIds]; } }

    public bool Enabled { get { return _enabled; } }
    public int Version { get { return _version; } }

    public void SetRoles(Guid[] roles, int version)
    {
        RequireCurrent(version);
        _roleIds = roles.Distinct().ToArray();
        _version++;
    }

    public void Disable(int version)
    {
        RequireCurrent(version);
        _enabled = false;
        _version++;
    }

    private void RequireCurrent(int version)
    {
        if (!_enabled || version != _version)
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
    }

    public Guid[] RolesFor(UserMembership member) =>
        _enabled && member.PositionIds.Contains(_id) && member.OrganizationIds.Contains(_organizationId) ? RoleIds : [];
}
