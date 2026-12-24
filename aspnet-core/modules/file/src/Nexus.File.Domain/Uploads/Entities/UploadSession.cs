using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Uploads;

public class UploadSession : CreationAuditedAggregateRoot<Guid>
{
    private Guid _storageId;
    private string _objectKey = null!;
    private string _originalFileName = null!;
    private string _contentType = null!;
    private long _fileSize;
    private string _metadata = null!;
    private string _status = null!;
    private Guid? _versionId;

    private UploadSession()
    {
    }

    public UploadSession(Guid id, Guid storageId, string originalFileName, string contentType, long fileSize, string metadata)
        : base(id)
    {
        _storageId = storageId;
        var key = id.ToString("N");
        _objectKey = $"blobs/{key[..2]}/{key[2..4]}/{key}";
        _originalFileName = originalFileName;
        _contentType = contentType;
        _fileSize = fileSize;
        _metadata = metadata;
        _status = "Uploading";
    }

    public Guid StorageId
    {
        get { return _storageId; }
        private set { _storageId = value; }
    }

    public string ObjectKey
    {
        get { return _objectKey; }
        private set { _objectKey = value; }
    }

    public string OriginalFileName
    {
        get { return _originalFileName; }
        private set { _originalFileName = value; }
    }

    public string ContentType
    {
        get { return _contentType; }
        private set { _contentType = value; }
    }

    public long FileSize
    {
        get { return _fileSize; }
        private set { _fileSize = value; }
    }

    public string Metadata
    {
        get { return _metadata; }
        private set { _metadata = value; }
    }

    public string Status
    {
        get { return _status; }
        private set { _status = value; }
    }

    public Guid? VersionId
    {
        get { return _versionId; }
        private set { _versionId = value; }
    }

    public UploadPart RecordContent(string sha256)
    {
        if (_status != "Uploading") throw new InvalidOperationException();
        _status = "Merged";
        return new UploadPart(Id, 1, _fileSize, sha256);
    }

    public void Complete(Guid versionId)
    {
        if (_status != "Merged") throw new InvalidOperationException();
        _versionId = versionId;
        _status = "Completed";
    }
}
