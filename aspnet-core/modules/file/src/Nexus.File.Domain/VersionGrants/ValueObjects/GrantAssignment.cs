namespace Nexus.File.VersionGrants;

public sealed class GrantAssignment
{
    private readonly Guid role;
    private readonly Guid? organization;
    private readonly string source;
    private readonly string sourceId;
    private readonly string feature;
    private readonly string purpose;
    private readonly string mandatory;

    public GrantAssignment(Guid role, Guid? organization, string source, string sourceId, string feature,
        string purpose, string mandatory)
    {
        if (role == Guid.Empty || organization == Guid.Empty || string.IsNullOrWhiteSpace(sourceId) ||
            (organization.HasValue ? source is not ("assignment" or "position") : source is not ("global" or "machine")) ||
            (source == "machine") != (purpose == "index") || mandatory != "all" || feature != (purpose switch
            {
                "list" => "GrantList",
                "create" => "GrantCreate",
                "revoke" => "GrantRevoke",
                "preview" => "VersionPreview",
                "download" => "VersionDownload",
                "qa" => "VersionQa",
                "index" => "VersionIndex",
                _ => throw new ArgumentException(nameof(purpose))
            })) throw new ArgumentException(nameof(source));
        this.role = role;
        this.organization = organization;
        this.source = source;
        this.sourceId = sourceId;
        this.feature = feature;
        this.purpose = purpose;
        this.mandatory = mandatory;
    }

    public Guid RoleId { get { return role; } }
    public Guid? OrganizationId { get { return organization; } }
    public string Source { get { return source; } }
    public string SourceId { get { return sourceId; } }
    public string Feature { get { return feature; } }
    public string Purpose { get { return purpose; } }
    public string Mandatory { get { return mandatory; } }
}
