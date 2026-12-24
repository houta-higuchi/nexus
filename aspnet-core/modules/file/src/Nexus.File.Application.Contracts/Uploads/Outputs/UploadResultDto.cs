using System.Text.Json.Serialization;

namespace Nexus.File.Uploads;

public sealed class UploadResultDto : UploadLookupDto
{
    private readonly Guid _fileId;
    private readonly Guid _versionId;
    private readonly string _fileName;
    private readonly int _version;
    private readonly long _size;
    private readonly string? _archiveStatus;
    private readonly DateTime _createdAt;

    public UploadResultDto(Guid fileId, Guid versionId, string fileName, int version, long size,
        string? archiveStatus, DateTime createdAt) : base("Completed")
    {
        _fileId = fileId;
        _versionId = versionId;
        _fileName = fileName;
        _version = version;
        _size = size;
        _archiveStatus = archiveStatus;
        _createdAt = createdAt;
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public Guid VersionId
    {
        get { return _versionId; }
    }

    public string FileName
    {
        get { return _fileName; }
    }

    public int Version
    {
        get { return _version; }
    }

    public long Size
    {
        get { return _size; }
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ArchiveStatus
    {
        get { return _archiveStatus; }
    }

    public DateTime CreatedAt
    {
        get { return _createdAt; }
    }
}
