namespace Nexus.File.FileReads;

public sealed class RetirementDto
{
    private readonly Guid fileId;
    private readonly Guid versionId;
    private readonly bool retired;

    public RetirementDto(Guid fileId, Guid versionId, bool retired)
    {
        this.fileId = fileId;
        this.versionId = versionId;
        this.retired = retired;
    }

    public Guid FileId { get { return fileId; } }
    public Guid VersionId { get { return versionId; } }
    public bool Retired { get { return retired; } }
}
