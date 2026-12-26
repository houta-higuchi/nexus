namespace Nexus.Iam.Organizations;

public sealed class MembershipDto
{
    private readonly Guid _userId;
    private readonly Guid[] _organizationIds;
    private readonly Guid[] _positionIds;
    private readonly Guid? _primaryId;
    private readonly int _version;

    public MembershipDto(Guid userId, Guid[] organizationIds, Guid[] positionIds, Guid? primaryId, int version)
    {
        _userId = userId;
        _organizationIds = organizationIds;
        _positionIds = positionIds;
        _primaryId = primaryId;
        _version = version;
    }

    public Guid UserId { get { return _userId; } }

    public Guid[] OrganizationIds { get { return _organizationIds; } }

    public Guid[] PositionIds { get { return _positionIds; } }

    public Guid? PrimaryId { get { return _primaryId; } }

    public int Version { get { return _version; } }
}
