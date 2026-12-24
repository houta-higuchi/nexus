using Nexus.File.Tags;
using System.Text.Json;

namespace Nexus.File.Files;

public sealed class FileDetailDto
{
    private readonly Guid _fileId;
    private readonly string _fileName;
    private readonly Guid _versionId;
    private readonly int _version;
    private readonly long _size;
    private readonly string _extension;
    private readonly DateTime _modifiedAt;
    private readonly string? _description;
    private readonly JsonElement _properties;
    private readonly Guid? _creatorId;
    private readonly DateTime _creationTime;
    private readonly FileTagDto[] _tags;
    private readonly long _tagRevision;

    public FileDetailDto(Guid fileId, string fileName, Guid versionId, int version, long size, string extension, DateTime modifiedAt, string? description, JsonElement properties, Guid? creatorId, DateTime creationTime, long tagRevision, FileTagDto[] tags)
    {
        _fileId = fileId;
        _fileName = fileName;
        _versionId = versionId;
        _version = version;
        _size = size;
        _extension = extension;
        _modifiedAt = modifiedAt;
        _description = description;
        _properties = properties;
        _creatorId = creatorId;
        _creationTime = creationTime;
        _tags = tags;
        _tagRevision = tagRevision;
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

    public string Extension
    {
        get { return _extension; }
    }

    public DateTime ModifiedAt
    {
        get { return _modifiedAt; }
    }

    public string? Description
    {
        get { return _description; }
    }

    public JsonElement Properties
    {
        get { return _properties; }
    }

    public Guid? CreatorId
    {
        get { return _creatorId; }
    }

    public DateTime CreationTime
    {
        get { return _creationTime; }
    }

    public long TagRevision
    {
        get { return _tagRevision; }
    }

    public FileTagDto[] Tags
    {
        get { return _tags; }
    }
}
