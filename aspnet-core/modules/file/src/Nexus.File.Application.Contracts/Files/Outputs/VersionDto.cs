namespace Nexus.File.Files;

public sealed class VersionDto
{
    private readonly Guid _fileId;
    private readonly string _fileName;
    private readonly Guid _versionId;
    private readonly int _version;
    private readonly long _size;

    public VersionDto(Guid fileId, string fileName, Guid versionId, int version, long size)
    {
        _fileId = fileId;
        _fileName = fileName;
        _versionId = versionId;
        _version = version;
        _size = size;
    }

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
}
