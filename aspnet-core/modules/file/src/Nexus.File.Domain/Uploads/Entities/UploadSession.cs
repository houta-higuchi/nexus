using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Data;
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

    public UploadSession(Guid id, Guid storageId, string originalFileName, string contentType, long fileSize, string metadata,
        string? expectedSha256 = null)
        : base(id)
    {
        if (fileSize is < 0 or > UploadLimits.MaxFileSize)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        _expectedSha256 = expectedSha256;
        _storageId = storageId;
        var key = id.ToString("N");
        _objectKey = $"blobs/{key[..2]}/{key[2..4]}/{key}";
        _originalFileName = originalFileName;
        _contentType = contentType;
        _fileSize = fileSize;
        _metadata = metadata;
        _status = "Uploading";
    }

    public static UploadSession Multipart(Guid id, Guid storageId, string name, long size, string metadata, string? sha256,
        string? contentType = null)
    {
        return new UploadSession(id, storageId, name, contentType ?? "application/octet-stream", size, metadata)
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

    public string StatusAt(DateTime now, UploadRetention policy)
    {
        var deadline = _expiresAt ?? CreationTime.AddHours(policy.IdleHours);
        if (now < deadline) return _status;
        if (_status is not ("Cancelled" or "Completed" or "Expired") && now < deadline.AddDays(policy.TerminalDays)) return "Expired";
        throw new BusinessException(UploadErrorCodes.UploadMissing);
    }

    public void Refresh(DateTime now, UploadRetention policy)
    {
        if (_expiresAt.HasValue && StatusAt(now, policy) is "Expired" or "Cancelled" or "Completed")
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        _expiresAt = now.AddHours(policy.IdleHours);
    }

    public long RequirePart(int number)
    {
        if (_multipartSize == null || _status is not ("Uploading" or "Uploaded"))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        return ExpectedSize(number);
    }

    public void RecordPart(UploadPart part, int receivedCount, DateTime now, UploadRetention policy)
    {
        if (RequirePart(part.PartNumber) != part.Size || part.UploadId != Id)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
        Refresh(now, policy);
        if (receivedCount + 1 == PartCount) _status = "Uploaded";
    }

    public void CorrectMetadata(string metadata, DateTime now, UploadRetention policy)
    {
        if (StatusAt(now, policy) is not ("Uploading" or "Uploaded" or "Merged"))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        _metadata = metadata;
    }

    public void Cancel(DateTime now, UploadRetention policy)
    {
        if (StatusAt(now, policy) is "Completed" or "Expired")
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        if (_status == "Cancelled") return;
        _status = "Cancelled";
        _expiresAt = now.AddDays(policy.TerminalDays);
    }

    public void BeginMerge(IReadOnlyList<UploadPart> parts, DateTime now, UploadRetention policy)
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
        ExtraProperties.Remove("CompletionError");
        _status = "Merging";
        Refresh(now, policy);
    }

    public bool HasMergeLease(DateTime now) =>
        _status == "Merging" && this.GetProperty<long>("MergeDeadline") > now.Ticks;

    public void ClaimMerge(Guid lease, DateTime now)
    {
        if (_status != "Merging" || HasMergeLease(now))
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        this.SetProperty("MergeExecutor", lease.ToString());
        this.SetProperty("MergeDeadline", now.AddMinutes(15).Ticks);
    }

    public bool ReleaseMerge(Guid lease, DateTime now)
    {
        if (!HasMergeLease(now) || this.GetProperty<string>("MergeExecutor") != lease.ToString()) return false;
        ExtraProperties.Remove("MergeExecutor");
        ExtraProperties.Remove("MergeDeadline");
        return true;
    }

    public string? GetCompletionError() => this.GetProperty<string>("CompletionError");

    public void FailCompletion(string code)
    {
        if (_status is not ("Merging" or "Merged")) return;
        AbortMerge();
        this.SetProperty("CompletionError", code);
    }

    public void AbortMerge()
    {
        if (_status == "Merging") _status = "Uploaded";
    }

    public void VerifyDigest(string sha256)
    {
        if (_expectedSha256 != null && _expectedSha256 != sha256 ||
            _mergedSha256 != null && _mergedSha256 != sha256)
            throw new BusinessException(UploadErrorCodes.InvalidUpload);
    }

    public void FinishMerge(string sha256)
    {
        if (_status != "Merging") throw new BusinessException(UploadErrorCodes.UploadConflict);
        VerifyDigest(sha256);
        _status = "Merged";
        _mergedSha256 = sha256;
    }

    public void SaveResult(string result, DateTime now, UploadRetention policy)
    {
        if (_status != "Completed") throw new InvalidOperationException();
        _result = result;
        _expiresAt = now.AddDays(policy.SessionDays);
    }

    public UploadPart RecordContent(string sha256)
    {
        if (_status != "Uploading" || _multipartSize != null)
            throw new BusinessException(UploadErrorCodes.UploadConflict);
        VerifyDigest(sha256);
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
