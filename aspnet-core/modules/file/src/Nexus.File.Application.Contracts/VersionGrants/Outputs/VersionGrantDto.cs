using System.Text.Json.Serialization;

namespace Nexus.File.VersionGrants;

public sealed class VersionGrantDto
{
    private readonly Guid id;
    private readonly Guid role;
    private readonly Guid? organization;
    private readonly string purpose;
    private readonly bool revoke;

    public VersionGrantDto(Guid grantId, Guid roleId, Guid? organizationId, string purpose, bool canRevoke)
    {
        id = grantId;
        role = roleId;
        organization = organizationId;
        this.purpose = purpose;
        revoke = canRevoke;
    }

    public Guid GrantId { get { return id; } }
    public Guid RoleId { get { return role; } }
    public string Scope { get { return organization.HasValue ? "organization" : "global"; } }

    [JsonIgnore(Condition = JsonIgnoreCondition.Never)]
    public Guid? OrganizationId { get { return organization; } }
    public string Purpose { get { return purpose; } }
    public bool CanRevoke { get { return revoke; } }
}
