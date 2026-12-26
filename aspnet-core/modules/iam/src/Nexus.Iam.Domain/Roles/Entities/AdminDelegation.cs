using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class AdminDelegation
{
    private readonly Guid _managerId;
    private readonly Guid[] _userIds;
    private readonly Guid[] _organizationIds;
    private readonly Guid[] _roleIds;
    private readonly Guid[] _assignableRoleIds;
    private readonly string[] _applications;
    private readonly Guid[] _policyIds;
    private readonly DateTimeOffset? _startsAt;
    private readonly DateTimeOffset? _endsAt;
    private readonly int _version;

    public AdminDelegation(Guid managerId, Guid[] userIds, Guid[] organizationIds,
        Guid[] roleIds, Guid[] assignableRoleIds, string[] applications,
        Guid[] policyIds, DateTimeOffset? startsAt, DateTimeOffset? endsAt,
        int version)
    {
        if (startsAt.HasValue != endsAt.HasValue || startsAt >= endsAt ||
            startsAt?.Ticks % TimeSpan.TicksPerMicrosecond > 0 || endsAt?.Ticks % TimeSpan.TicksPerMicrosecond > 0)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        _managerId = managerId;
        _userIds = [.. userIds];
        _organizationIds = [.. organizationIds];
        _roleIds = [.. roleIds];
        _assignableRoleIds = [.. assignableRoleIds];
        _applications = [.. applications];
        _policyIds = [.. policyIds];
        _startsAt = startsAt?.ToUniversalTime();
        _endsAt = endsAt?.ToUniversalTime();
        _version = version;
    }

    public bool AllowsAssignment(Guid organizationId, Guid roleId, DateTimeOffset? start, DateTimeOffset? end) =>
        _organizationIds.Contains(organizationId) && _assignableRoleIds.Contains(roleId) &&
        (_startsAt == null || start >= _startsAt && end <= _endsAt);

    public Guid ManagerId { get { return _managerId; } }
    public Guid[] UserIds { get { return [.. _userIds]; } }
    public Guid[] OrganizationIds { get { return [.. _organizationIds]; } }
    public Guid[] RoleIds { get { return [.. _roleIds]; } }
    public Guid[] AssignableRoleIds { get { return [.. _assignableRoleIds]; } }
    public string[] Applications { get { return [.. _applications]; } }
    public Guid[] PolicyIds { get { return [.. _policyIds]; } }
    public DateTimeOffset? StartsAt { get { return _startsAt; } }
    public DateTimeOffset? EndsAt { get { return _endsAt; } }
    public int Version { get { return _version; } }
}
