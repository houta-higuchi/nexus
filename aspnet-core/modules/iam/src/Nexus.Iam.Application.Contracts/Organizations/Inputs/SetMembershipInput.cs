using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Organizations;

public sealed class SetMembershipInput
{
    private readonly Guid[] _organizationIds;
    private readonly Guid? _primaryId;
    private readonly int _version;

    public SetMembershipInput(Guid[] organizationIds, Guid? primaryId, int version)
    {
        _organizationIds = organizationIds;
        _primaryId = primaryId;
        _version = version;
    }

    [Required]
    public Guid[] OrganizationIds { get { return _organizationIds; } init { _organizationIds = value; } }

    [JsonRequired]
    public Guid? PrimaryId { get { return _primaryId; } init { _primaryId = value; } }

    [JsonRequired, Range(0, int.MaxValue)]
    public int Version { get { return _version; } init { _version = value; } }
}
