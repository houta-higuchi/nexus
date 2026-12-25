using System.ComponentModel.DataAnnotations;

namespace Nexus.Iam.Organizations;

public sealed class TransferInput
{
    private readonly SetMembershipInput _membership;
    private readonly Guid[] _positionIds;

    public TransferInput(SetMembershipInput membership, Guid[] positionIds)
    {
        _membership = membership;
        _positionIds = positionIds;
    }

    [Required]
    public SetMembershipInput Membership { get { return _membership; } }

    [Required, MaxLength(200)]
    public Guid[] PositionIds { get { return _positionIds; } }
}
