using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class VersionGrantInput
{
    private Guid role;
    private Guid? organization;
    private string scope = null!;
    private string purpose = null!;

    public required Guid RoleId { get { return role; } init { role = value; } }
    public required Guid? OrganizationId { get { return organization; } init { organization = value; } }
    public required string Scope { get { return scope; } init { scope = value; } }
    public required string Purpose { get { return purpose; } init { purpose = value; } }
}
