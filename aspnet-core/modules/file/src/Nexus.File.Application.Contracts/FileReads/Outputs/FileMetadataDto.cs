namespace Nexus.File.FileReads;

public sealed class FileMetadataDto
{
    private readonly Guid fileId;
    private readonly Guid versionId;
    private readonly string fileName;
    private readonly int version;
    private readonly string type;

    public FileMetadataDto(Guid fileId, Guid versionId, string fileName, int version, string type)
    {
        this.fileId = fileId;
        this.versionId = versionId;
        this.fileName = fileName;
        this.version = version;
        this.type = type;
    }

    public Guid FileId { get { return fileId; } }
    public Guid VersionId { get { return versionId; } }
    public string FileName { get { return fileName; } }
    public int Version { get { return version; } }
    public string Type { get { return type; } }
}
