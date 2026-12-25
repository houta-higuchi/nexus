using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Roles;

public sealed class SetDelegationInput
{
    private readonly Guid[] _userIds;
    private readonly Guid[] _organizationIds;
    private readonly Guid[] _roleIds;
    private readonly Guid[] _assignableRoleIds;
    private readonly string[] _applications;
    private readonly Guid[] _policyIds;
    private readonly DateTimeOffset? _startsAt;
    private readonly DateTimeOffset? _endsAt;
    private readonly int _version;

    public SetDelegationInput(Guid[] userIds, Guid[] organizationIds, Guid[] roleIds,
        Guid[] assignableRoleIds, string[] applications, Guid[] policyIds,
        DateTimeOffset? startsAt, DateTimeOffset? endsAt, int version)
    {
        _userIds = userIds;
        _organizationIds = organizationIds;
        _roleIds = roleIds;
        _assignableRoleIds = assignableRoleIds;
        _applications = applications;
        _policyIds = policyIds;
        _startsAt = startsAt;
        _endsAt = endsAt;
        _version = version;
    }

    [Required, MaxLength(1000)]
    public Guid[] UserIds { get { return _userIds; } }
    [Required, MaxLength(1000)]
    public Guid[] OrganizationIds { get { return _organizationIds; } }
    [Required, MaxLength(1000)]
    public Guid[] RoleIds { get { return _roleIds; } }
    [Required, MaxLength(1000)]
    public Guid[] AssignableRoleIds { get { return _assignableRoleIds; } }
    [Required, MaxLength(1000)]
    public string[] Applications { get { return _applications; } }
    [Required, MaxLength(1000)]
    public Guid[] PolicyIds { get { return _policyIds; } }
    public DateTimeOffset? StartsAt { get { return _startsAt; } }
    public DateTimeOffset? EndsAt { get { return _endsAt; } }
    public int Version { get { return _version; } }
}
