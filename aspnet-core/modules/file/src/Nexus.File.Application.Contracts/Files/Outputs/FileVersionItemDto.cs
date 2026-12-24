namespace Nexus.File.Files;

public sealed class FileVersionItemDto
{
    private readonly Guid _versionId;
    private readonly int _version;
    private readonly string _originalFileName;
    private readonly string? _description;
    private readonly long _size;
    private readonly DateTime _creationTime;
    private readonly Guid? _creatorId;

    public FileVersionItemDto(Guid versionId, int version, string originalFileName, string? description,
        long size, DateTime creationTime, Guid? creatorId)
    {
        _versionId = versionId;
        _version = version;
        _originalFileName = originalFileName;
        _description = description;
        _size = size;
        _creationTime = creationTime;
        _creatorId = creatorId;
    }

    public Guid VersionId { get { return _versionId; } }
    public int Version { get { return _version; } }
    public string OriginalFileName { get { return _originalFileName; } }
    public string? Description { get { return _description; } }
    public long Size { get { return _size; } }
    public DateTime CreationTime { get { return _creationTime; } }
    public Guid? CreatorId { get { return _creatorId; } }
}
