using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class LaunchReceiptDto
{
    private Guid launchId;
    private DateTimeOffset expiresAt;

    public required Guid LaunchId { get { return launchId; } init { launchId = value; } }
    public required DateTimeOffset ExpiresAt { get { return expiresAt; } init { expiresAt = value; } }
}
