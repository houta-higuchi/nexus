using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ServiceGrantInput
{
    private Guid role;
    private Guid? version;
    private string principal = null!;
    private string scope = null!;
    private string purpose = null!;

    public required Guid RoleId { get { return role; } init { role = value; } }
    public Guid? VersionId { get { return version; } init { version = value; } }
    public required string Principal { get { return principal; } init { principal = value; } }
    public required string VersionScope { get { return scope; } init { scope = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }
}
