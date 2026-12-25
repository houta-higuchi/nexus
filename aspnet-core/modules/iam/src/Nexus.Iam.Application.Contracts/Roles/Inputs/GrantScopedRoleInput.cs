using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Roles;

public sealed class GrantScopedRoleInput
{
    private readonly Guid _organizationId;
    private readonly Guid _roleId;
    private readonly string _reason;
    private readonly int _version;
    private readonly DateTimeOffset? _startsAt;
    private readonly DateTimeOffset? _endsAt;

    public GrantScopedRoleInput(Guid organizationId, Guid roleId, string reason, int version,
        DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null)
    {
        _organizationId = organizationId;
        _roleId = roleId;
        _reason = reason;
        _version = version;
        _startsAt = startsAt;
        _endsAt = endsAt;
    }

    public DateTimeOffset? StartsAt { get { return _startsAt; } }
    public DateTimeOffset? EndsAt { get { return _endsAt; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid RoleId { get { return _roleId; } }
    [Required, MaxLength(200)]
    public string Reason { get { return _reason; } }
    [Range(1, int.MaxValue)]
    public int Version { get { return _version; } }
}
