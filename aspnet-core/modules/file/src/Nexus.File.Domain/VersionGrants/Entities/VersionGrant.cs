using Volo.Abp.Domain.Entities;

namespace Nexus.File.VersionGrants;

public sealed class VersionGrant : Entity<Guid>
{
    private Guid fileId;
    private Guid? versionId;
    private string principal = null!;
    private string versionScope = null!;
    private Guid roleId;
    private Guid? organizationId;
    private string purpose = null!;
    private Guid grantedBy;
    private DateTime grantedAt;

    private Guid? revokedBy;
    private DateTime? revokedAt;

    private VersionGrant()
    {
    }

    public VersionGrant(Guid id, Guid fileId, Guid? versionId, Guid roleId, Guid? organizationId, string purpose,
        Guid grantedBy, DateTime grantedAt, string? principal = null) : base(id)
    {
        principal ??= purpose == "index" ? "index" : "user";
        if (fileId == Guid.Empty || versionId == Guid.Empty || roleId == Guid.Empty || organizationId == Guid.Empty ||
            grantedBy == Guid.Empty || purpose is not ("preview" or "download" or "qa" or "index") ||
            principal is not ("user" or "index" or "online" or "worker") ||
            (principal == "index") != (purpose == "index") || principal == "worker" && purpose != "qa" ||
            principal != "user" && organizationId.HasValue) throw new ArgumentException(nameof(purpose));
        this.principal = principal;
        versionScope = versionId.HasValue ? "fixed" : "wholeFile";
        this.fileId = fileId;
        this.versionId = versionId;
        this.roleId = roleId;
        this.organizationId = organizationId;
        this.purpose = purpose;
        this.grantedBy = grantedBy;
        this.grantedAt = grantedAt;
    }

    public Guid FileId { get { return fileId; } private set { fileId = value; } }
    public string Principal { get { return principal; } private set { principal = value; } }
    public string VersionScope { get { return versionScope; } private set { versionScope = value; } }
    public Guid? VersionId { get { return versionId; } private set { versionId = value; } }
    public Guid RoleId { get { return roleId; } private set { roleId = value; } }
    public Guid? OrganizationId { get { return organizationId; } private set { organizationId = value; } }
    public string Purpose { get { return purpose; } private set { purpose = value; } }
    public Guid GrantedBy { get { return grantedBy; } private set { grantedBy = value; } }
    public DateTime GrantedAt { get { return grantedAt; } private set { grantedAt = value; } }

    public Guid? RevokedBy { get { return revokedBy; } private set { revokedBy = value; } }
    public DateTime? RevokedAt { get { return revokedAt; } private set { revokedAt = value; } }

    public void Revoke(Guid actor, DateTime now)
    {
        if (actor == Guid.Empty || revokedAt != null) throw new InvalidOperationException();
        revokedAt = now;
        revokedBy = actor;
    }

    public bool Allows(Guid file, Guid version, string use, IEnumerable<GrantAssignment> assignments) =>
        revokedAt == null && file == fileId && version != Guid.Empty &&
        (versionScope == "wholeFile" ? versionId == null : versionScope == "fixed" && version == versionId) &&
        principal == (use == "index" ? "index" : "user") && purpose == use && assignments.Any(a =>
            a.RoleId == roleId && a.OrganizationId == organizationId && a.Purpose == use);
}
