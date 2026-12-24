namespace Nexus.File.Tasks;

public sealed class FileTaskDto
{
    private readonly Guid _id;
    private readonly string _type;
    private readonly string _status;
    private readonly DateTime _creationTime;
    private readonly DateTime? _startedAt;
    private readonly DateTime? _finishedAt;
    private readonly long _processed;
    private readonly long _failed;
    private readonly int _retryCount;
    private readonly string? _lastError;
    private readonly bool _canPause;
    private readonly bool _canRetry;
    private readonly bool _canCancel;
    private readonly string? _operation;
    private readonly int? _total;

    public FileTaskDto(Guid id, string type, string status, DateTime creationTime, DateTime? startedAt, DateTime? finishedAt, long processed, long failed, int retryCount, string? lastError, bool canPause, bool canRetry, bool canCancel, string? operation, int? total)
    {
        _id = id;
        _type = type;
        _status = status;
        _creationTime = creationTime;
        _startedAt = startedAt;
        _finishedAt = finishedAt;
        _processed = processed;
        _failed = failed;
        _retryCount = retryCount;
        _lastError = lastError;
        _canPause = canPause;
        _canRetry = canRetry;
        _canCancel = canCancel;
        _operation = operation;
        _total = total;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Type
    {
        get { return _type; }
    }

    public string Status
    {
        get { return _status; }
    }

    public DateTime CreationTime
    {
        get { return _creationTime; }
    }

    public DateTime? StartedAt
    {
        get { return _startedAt; }
    }

    public DateTime? FinishedAt
    {
        get { return _finishedAt; }
    }

    public long Processed
    {
        get { return _processed; }
    }

    public long Failed
    {
        get { return _failed; }
    }

    public int RetryCount
    {
        get { return _retryCount; }
    }

    public string? LastError
    {
        get { return _lastError; }
    }

    public bool CanPause
    {
        get { return _canPause; }
    }

    public bool CanRetry
    {
        get { return _canRetry; }
    }

    public bool CanCancel
    {
        get { return _canCancel; }
    }

    public string? Operation
    {
        get { return _operation; }
    }

    public int? Total
    {
        get { return _total; }
    }
}
