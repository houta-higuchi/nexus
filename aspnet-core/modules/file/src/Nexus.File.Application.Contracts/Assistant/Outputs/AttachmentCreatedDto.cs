namespace Nexus.File.Assistant;

public sealed class AttachmentCreatedDto
{
    public Guid FileId { get { return field; } }
    public Guid VersionId { get { return field; } }
    public int Version { get { return field; } }
    public string FileName { get { return field; } }
    public long ExpiresAt { get { return field; } }

    public AttachmentCreatedDto(Guid fileId, Guid versionId, int version, string fileName, long expiresAt)
    {
        FileId = fileId;
        VersionId = versionId;
        Version = version;
        FileName = fileName;
        ExpiresAt = expiresAt;
    }
}
