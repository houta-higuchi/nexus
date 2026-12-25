using Nexus.Iam.Errors;
using Nexus.Iam.Organizations;
using Nexus.Iam.Users;
using Volo.Abp;

namespace Nexus.Iam.Roles;

public sealed class ScopedRoleAssignment
{
    private readonly Guid _id;
    private readonly Guid _userId;
    private readonly Guid _roleId;
    private readonly Guid _organizationId;
    private readonly Guid _grantedBy;
    private readonly string _reason;
    private readonly DateTimeOffset _grantedAt;
    private DateTimeOffset? _revokedAt;
    private Guid? _revokedBy;

    private ScopedRoleAssignment(Guid id, Guid userId, Guid roleId, Guid organizationId,
        Guid grantedBy, string reason, DateTimeOffset grantedAt)
    {
        _id = id;
        _userId = userId;
        _roleId = roleId;
        _organizationId = organizationId;
        _grantedBy = grantedBy;
        _reason = reason;
        _grantedAt = grantedAt;
    }

    public Guid Id { get { return _id; } }
    public Guid UserId { get { return _userId; } }
    public Guid RoleId { get { return _roleId; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid GrantedBy { get { return _grantedBy; } }
    public string Reason { get { return _reason; } }
    public DateTimeOffset GrantedAt { get { return _grantedAt; } }
    public DateTimeOffset? RevokedAt { get { return _revokedAt; } }
    public Guid? RevokedBy { get { return _revokedBy; } }

    public static ScopedRoleAssignment Grant(Guid id, UserMembership member, int version, Guid organizationId,
        Guid roleId, string roleName, Guid actor, string reason, DateTimeOffset now)
    {
        if (roleName == AdministratorGuard.Role)
            throw new BusinessException(RoleErrorCodes.ProtectedRole);
        if (member.Version != version || !member.OrganizationIds.Contains(organizationId))
            throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        if (string.IsNullOrWhiteSpace(reason) || reason.Length > 200)
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        return new ScopedRoleAssignment(id, member.UserId, roleId, organizationId, actor, reason.Trim(), now);
    }

    public void Revoke(Guid actor, DateTimeOffset now)
    {
        if (_revokedAt.HasValue) throw new BusinessException(IamErrorCodes.ConcurrencyConflict);
        _revokedBy = actor;
        _revokedAt = now;
    }
}
