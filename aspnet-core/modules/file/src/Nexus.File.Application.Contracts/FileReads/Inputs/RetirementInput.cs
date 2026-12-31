namespace Nexus.File.FileReads;

public sealed class RetirementInput
{
    private readonly Guid fileId;
    private readonly Guid versionId;

    public RetirementInput(Guid fileId, Guid versionId)
    {
        this.fileId = fileId;
        this.versionId = versionId;
    }

    public Guid FileId { get { return fileId; } }
    public Guid VersionId { get { return versionId; } }
}
