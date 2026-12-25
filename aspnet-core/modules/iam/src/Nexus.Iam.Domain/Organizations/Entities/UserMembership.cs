using Nexus.Iam.Roles;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.Organizations;

public sealed class UserMembership
{
    private readonly Guid _userId;
    private Guid[] _organizationIds = [];
    private Guid[] _positionIds = [];
    private Guid? _primaryId;
    private int _version;

    public UserMembership(Guid userId)
    {
        _userId = userId;
    }

    public int Version { get { return _version; } private set { _version = value; } }
    public Guid UserId { get { return _userId; } }
    public Guid[] OrganizationIds { get { return [.. _organizationIds]; } }
    public Guid? PrimaryId { get { return _primaryId; } }

    public Guid[] PositionIds { get { return [.. _positionIds]; } }

    public void Transfer(OrganizationTree tree, Guid[] organizations, Guid? primary, Position[] positions)
    {
        if (positions.Any(p => !p.Enabled || !organizations.Contains(p.OrganizationId)))
            throw new BusinessException(OrganizationErrorCodes.InvalidMembership);
        Assign(tree, organizations, primary);
        _positionIds = positions.Select(p => p.Id).Distinct().ToArray();
    }

    public void EndDepartedRoles(IEnumerable<ScopedRoleAssignment> assignments, Guid actor, DateTimeOffset now)
    {
        foreach (var role in assignments)
            if (role.UserId == _userId && role.RevokedAt == null && !_organizationIds.Contains(role.OrganizationId))
                role.Revoke(actor, now);
    }

    public void Assign(OrganizationTree tree, Guid[] organizationIds, Guid? primaryId)
    {
        if (organizationIds.Distinct().Count() != organizationIds.Length ||
            (primaryId.HasValue ? !organizationIds.Contains(primaryId.Value) : organizationIds.Length > 0))
            throw new BusinessException(OrganizationErrorCodes.InvalidMembership);
        foreach (var id in organizationIds) tree.Require(id);
        _organizationIds = [.. organizationIds];
        _primaryId = primaryId;
        _version++;
    }
}
