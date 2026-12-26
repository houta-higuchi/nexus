namespace Nexus.File.Uploads;

public sealed class UploadSessionDto : UploadLookupDto
{
    private readonly string? _completionError;
    private readonly Guid _uploadId;
    private readonly long _partSize;
    private readonly PartRangeDto[] _receivedParts;
    private readonly DateTime _expiresAt;

    public UploadSessionDto(Guid uploadId, string status, long partSize, PartRangeDto[] receivedParts, DateTime expiresAt,
        string? completionError = null) : base(status)
    {
        _completionError = completionError;
        _uploadId = uploadId;
        _partSize = partSize;
        _receivedParts = receivedParts;
        // 首次响应与 PostgreSQL 查回的会话都使用整微秒。
        _expiresAt = expiresAt.AddTicks(-(expiresAt.Ticks % TimeSpan.TicksPerMicrosecond));
    }

    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CompletionError
    {
        get { return _completionError; }
    }

    public Guid UploadId
    {
        get { return _uploadId; }
    }

    public long PartSize
    {
        get { return _partSize; }
    }

    public PartRangeDto[] ReceivedParts
    {
        get { return _receivedParts; }
    }

    public DateTime ExpiresAt
    {
        get { return _expiresAt; }
    }
}
