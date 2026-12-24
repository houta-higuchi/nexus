using Nexus.File.Tags;

namespace Nexus.File.Files;

public sealed class FileItemDto
{
    private readonly Guid _fileId;
    private readonly string _fileName;
    private readonly Guid _versionId;
    private readonly int _version;
    private readonly long _size;
    private readonly string _extension;
    private readonly DateTime _modifiedAt;
    private readonly FileTagDto[] _tags;

    public FileItemDto(Guid fileId, string fileName, Guid versionId, int version, long size, string extension, DateTime modifiedAt, FileTagDto[] tags)
    {
        _fileId = fileId;
        _fileName = fileName;
        _versionId = versionId;
        _version = version;
        _size = size;
        _extension = extension;
        _modifiedAt = modifiedAt;
        _tags = tags;
    }

    public FileTagDto[] Tags { get { return _tags; } }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public string FileName
    {
        get { return _fileName; }
    }

    public Guid VersionId
    {
        get { return _versionId; }
    }

    public int Version
    {
        get { return _version; }
    }

    public long Size
    {
        get { return _size; }
    }

    public string Extension
    {
        get { return _extension; }
    }

    public DateTime ModifiedAt
    {
        get { return _modifiedAt; }
    }
}
