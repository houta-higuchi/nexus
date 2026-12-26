using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class WholeGrantInput : VersionGrantInput
{
    private string versionScope = null!;

    public required string VersionScope { get { return versionScope; } init { versionScope = value; } }
}
