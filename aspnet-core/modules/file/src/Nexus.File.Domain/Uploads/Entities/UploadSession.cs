using Nexus.File.Errors;
using Volo.Abp;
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
    private long? _multipartSize;
    private string? _expectedSha256;
    private DateTime? _expiresAt;
    private string? _mergedSha256;
    private string? _result;

    private UploadSession()
    {
    }

    public UploadSession(Guid id, Guid storageId, string originalFileName, string contentType, long fileSize, string metadata)
        : base(id)
    {
        if (fileSize is < 0 or > UploadLimits.MaxFileSize)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        _storageId = storageId;
        var key = id.ToString("N");
        _objectKey = $"blobs/{key[..2]}/{key[2..4]}/{key}";
        _originalFileName = originalFileName;
        _contentType = contentType;
        _fileSize = fileSize;
        _metadata = metadata;
        _status = "Uploading";
    }

    public static UploadSession Multipart(Guid id, Guid storageId, string name, long size, string metadata, string? sha256)
    {
        return new UploadSession(id, storageId, name, "application/octet-stream", size, metadata)
        {
            _multipartSize = 8 * 1024 * 1024,
            _expectedSha256 = sha256?.ToLowerInvariant(),
            _status = size == 0 ? "Uploaded" : "Uploading"
        };
    }

    public long? MultipartSize
    {
        get { return _multipartSize; }
        private set { _multipartSize = value; }
    }

    public string? ExpectedSha256
    {
        get { return _expectedSha256; }
        private set { _expectedSha256 = value; }
    }

    public DateTime? ExpiresAt
    {
        get { return _expiresAt; }
        private set { _expiresAt = value; }
    }

    public string? MergedSha256
    {
        get { return _mergedSha256; }
        private set { _mergedSha256 = value; }
    }

    public string? Result
    {
        get { return _result; }
        private set { _result = value; }
    }

    public long PartSize
    {
        get { return _multipartSize ?? Math.Max(_fileSize, 1); }
    }

    public int PartCount
    {
        get { return _multipartSize == null ? 1 : (int)((_fileSize + PartSize - 1) / PartSize); }
    }

    public long ExpectedSize(int number)
    {
        if (number < 1 || number > PartCount)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        return number < PartCount ? PartSize : _fileSize - (number - 1) * PartSize;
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

    public void Refresh(DateTime now)
    {
        _expiresAt = now.AddHours(24);
    }

    public long RequirePart(int number)
    {
        if (_multipartSize == null || _status is not ("Uploading" or "Uploaded"))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        return ExpectedSize(number);
    }

    public void RecordPart(UploadPart part, int receivedCount, DateTime now)
    {
        if (RequirePart(part.PartNumber) != part.Size || part.UploadId != Id)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        Refresh(now);
        if (receivedCount + 1 == PartCount) _status = "Uploaded";
    }

    public void Cancel()
    {
        if (_status is "Completed" or "Expired")
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        _status = "Cancelled";
    }

    public void BeginMerge(IReadOnlyList<UploadPart> parts, DateTime now)
    {
        if (_status is "Cancelled" or "Expired")
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        if (_status != "Uploaded" || parts.Count != PartCount)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        for (var i = 0; i < parts.Count; i++)
        {
            var part = parts[i];
            if (part.UploadId != Id || part.PartNumber != i + 1 || part.Size != ExpectedSize(i + 1))
                throw new BusinessException(UploadErrorCodes.InvalidUpload);
        }
        _status = "Merging";
        Refresh(now);
    }

    public void AbortMerge()
    {
        if (_status == "Merging") _status = "Uploaded";
    }

    public void VerifyDigest(string sha256)
    {
        if (_expectedSha256 != null && _expectedSha256 != sha256)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
    }

    public void FinishMerge(string sha256)
    {
        if (_status != "Merging") throw new BusinessException(UploadErrorCodes.UploadConflict);
        VerifyDigest(sha256);
        _status = "Merged";
        _mergedSha256 = sha256;
    }

    public void SaveResult(string result)
    {
        if (_status != "Completed") throw new InvalidOperationException();
        _result = result;
    }

    public UploadPart RecordContent(string sha256)
    {
        if (_status != "Uploading") throw new InvalidOperationException();
        _status = "Merged";
        _mergedSha256 = sha256;
        return new UploadPart(Id, 1, _fileSize, sha256);
    }

    public void Complete(Guid versionId)
    {
        if (_status != "Merged") throw new BusinessException(UploadErrorCodes.UploadConflict);
        _versionId = versionId;
        _status = "Completed";
    }
}
