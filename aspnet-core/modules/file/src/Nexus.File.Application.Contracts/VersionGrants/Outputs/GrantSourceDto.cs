namespace Nexus.File.VersionGrants;

public sealed class GrantSourceDto : VersionGrantDto
{
    private readonly string principal;
    private readonly string versionScope;

    public GrantSourceDto(Guid grantId, Guid roleId, Guid? organizationId, string purpose, bool canRevoke,
        string principal, string versionScope) : base(grantId, roleId, organizationId, purpose, canRevoke)
    {
        this.principal = principal;
        this.versionScope = versionScope;
    }

    public string Principal { get { return principal; } }
    public string VersionScope { get { return versionScope; } }
}
