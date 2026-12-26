namespace Nexus.Iam.Roles;

public sealed class ScopedRoleDto
{
    private readonly Guid _id;
    private readonly Guid _organizationId;
    private readonly Guid _roleId;
    private readonly string _reason;
    private readonly DateTimeOffset? _startsAt;
    private readonly DateTimeOffset? _endsAt;
    private readonly Guid _grantedBy;
    private readonly DateTimeOffset _grantedAt;
    private readonly Guid? _revokedBy;
    private readonly DateTimeOffset? _revokedAt;

    public ScopedRoleDto(Guid id, Guid organizationId, Guid roleId, string reason,
        DateTimeOffset? startsAt, DateTimeOffset? endsAt, Guid grantedBy, DateTimeOffset grantedAt,
        Guid? revokedBy, DateTimeOffset? revokedAt)
    {
        _id = id;
        _organizationId = organizationId;
        _roleId = roleId;
        _reason = reason;
        _startsAt = startsAt;
        _endsAt = endsAt;
        _grantedBy = grantedBy;
        _grantedAt = grantedAt;
        _revokedBy = revokedBy;
        _revokedAt = revokedAt;
    }

    public Guid Id { get { return _id; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid RoleId { get { return _roleId; } }
    public string Reason { get { return _reason; } }
    public DateTimeOffset? StartsAt { get { return _startsAt; } }
    public DateTimeOffset? EndsAt { get { return _endsAt; } }
    public Guid GrantedBy { get { return _grantedBy; } }
    public DateTimeOffset GrantedAt { get { return _grantedAt; } }
    public Guid? RevokedBy { get { return _revokedBy; } }
    public DateTimeOffset? RevokedAt { get { return _revokedAt; } }
    public string Source { get { return _endsAt.HasValue ? "Temporary" : "Direct"; } }
}
