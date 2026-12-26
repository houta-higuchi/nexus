using Volo.Abp.Domain.Entities;

namespace Nexus.File.VersionGrants;

public sealed class VersionGrant : Entity<Guid>
{
    private Guid fileId;
    private Guid versionId;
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

    public VersionGrant(Guid id, Guid fileId, Guid versionId, Guid roleId, Guid? organizationId, string purpose,
        Guid grantedBy, DateTime grantedAt) : base(id)
    {
        if (fileId == Guid.Empty || versionId == Guid.Empty || roleId == Guid.Empty || organizationId == Guid.Empty ||
            grantedBy == Guid.Empty || purpose is not ("preview" or "download" or "qa" or "index") ||
            purpose == "index" && organizationId.HasValue) throw new ArgumentException(nameof(purpose));
        this.fileId = fileId;
        this.versionId = versionId;
        this.roleId = roleId;
        this.organizationId = organizationId;
        this.purpose = purpose;
        this.grantedBy = grantedBy;
        this.grantedAt = grantedAt;
    }

    public Guid FileId { get { return fileId; } private set { fileId = value; } }
    public Guid VersionId { get { return versionId; } private set { versionId = value; } }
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
        revokedAt == null && file == fileId && version == versionId && purpose == use && assignments.Any(a =>
            a.RoleId == roleId && a.OrganizationId == organizationId && a.Purpose == use);
}
