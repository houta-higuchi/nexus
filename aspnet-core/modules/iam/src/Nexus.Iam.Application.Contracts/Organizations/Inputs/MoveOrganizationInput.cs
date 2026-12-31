using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Iam.Organizations;

public sealed class MoveOrganizationInput
{
    private readonly Guid? _parentId;
    private readonly int _version;

    public MoveOrganizationInput(Guid? parentId, int version)
    {
        _parentId = parentId;
        _version = version;
    }

    [JsonRequired]
    public Guid? ParentId { get { return _parentId; } init { _parentId = value; } }

    [Range(1, int.MaxValue)]
    public int Version { get { return _version; } init { _version = value; } }
}
