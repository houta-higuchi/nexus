using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class InspectGrantInput
{
    private Guid userId;
    private string purpose = null!;

    public required Guid UserId { get { return userId; } init { userId = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }
}
