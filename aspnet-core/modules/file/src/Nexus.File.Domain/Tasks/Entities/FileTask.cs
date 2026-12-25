using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Data;
using System.Text.Json;
using Nexus.File.Archives;
using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Tasks;

public class FileTask : CreationAuditedAggregateRoot<Guid>
{
    private Guid _targetId;
    private string _type = null!;
    private string _status = null!;

    private Guid? _leaseId;
    private DateTime? _availableAt;
    private string? _progress;
    private int _retryCount;
    private string? _lastError;

    private string? _payload;
    private int _manualRetries;

    public string? Payload
    {
        get { return _payload; }
        private set { _payload = value; }
    }

    public int ManualRetries
    {
        get { return _manualRetries; }
        private set { _manualRetries = value; }
    }

    private DateTime? _startedAt;
    private DateTime? _finishedAt;

    public DateTime? StartedAt
    {
        get { return _startedAt; }
        private set { _startedAt = value; }
    }

    public DateTime? FinishedAt
    {
        get { return _finishedAt; }
        private set { _finishedAt = value; }
    }

    private FileTask()
    {
    }

    public FileTask(Guid id, Guid targetId, FileTaskGroup group = FileTaskGroup.Archive) : base(id)
    {
        _targetId = targetId;
        _type = group.ToString();
        _status = "Pending";
    }

    public static FileTask Recalculate(Guid id, Guid ruleId, long revision) =>
        new FileTask(id, ruleId, FileTaskGroup.Recalculate)
        {
            Progress = JsonSerializer.Serialize(new ArchiveProgress(revision, null, 0))
        };

    public static FileTask DeleteDirectory(Guid id, Guid directoryId)
    {
        return new FileTask(id, directoryId, FileTaskGroup.BatchFiles) { Progress = "DeleteDirectory" };
    }

    public TimeSpan? RetryDelay(int retryCount, bool transient)
    {
        if (!transient || Type == nameof(FileTaskGroup.UploadMerge)) return null;
        return retryCount switch
        {
            0 => TimeSpan.FromSeconds(10),
            1 => TimeSpan.FromSeconds(30),
            2 => TimeSpan.FromMinutes(2),
            3 => TimeSpan.FromMinutes(10),
            4 => TimeSpan.FromMinutes(30),
            _ => null
        };
    }

    public Guid? LeaseId
    {
        get { return _leaseId; }
        private set { _leaseId = value; }
    }

    public DateTime? AvailableAt
    {
        get { return _availableAt; }
        private set { _availableAt = value; }
    }

    public string? Progress
    {
        get { return _progress; }
        private set { _progress = value; }
    }

    public int RetryCount
    {
        get { return _retryCount; }
        private set { _retryCount = value; }
    }

    public string? LastError
    {
        get { return _lastError; }
        private set { _lastError = value; }
    }

    public Guid TargetId
    {
        get { return _targetId; }
        private set { _targetId = value; }
    }

    public string Type
    {
        get { return _type; }
        private set { _type = value; }
    }

    public string Status
    {
        get { return _status; }
        private set { _status = value; }
    }

    public static FileTask MergeTags(Guid id, Guid source, Guid target) =>
        new FileTask(id, source, FileTaskGroup.MergeTags)
        {
            Progress = JsonSerializer.Serialize(new Tags.MergeProgress(target, 0))
        };

    public static FileTask Batch(Guid id, string payload) =>
        new FileTask(id, id, FileTaskGroup.BatchFiles)
        {
            Payload = payload,
            Progress = JsonSerializer.Serialize(new BatchProgress(null, 0, 0, false))
        };

    public void BindInitiator(string proof)
    {
        if (Type != "BatchFiles" || Payload == null || Status != "Pending" || InitiatorProof() != null ||
            string.IsNullOrWhiteSpace(proof)) throw new BusinessException(FileTaskErrorCodes.Invalid);
        this.SetProperty("BatchInitiator", proof);
    }

    public string? InitiatorProof() => this.GetProperty<string>("BatchInitiator");

    public bool CanCancel() => Type == "BatchFiles" && Payload != null &&
        Status is "Pending" or "Running" or "Paused";

    public bool CanRetry() => Status == "Failed" && Type != "UploadMerge";

    public bool CanPause() => Type is "MergeTags" or "Recalculate" or "BatchFiles" &&
        Status is "Pending" or "Running";

    public void Control(string action, DateTime now)
    {
        _status = action switch
        {
            "cancel" when CanCancel() => "Cancelled",
            "retry" when CanRetry() => "Pending",
            "pause" when CanPause() => "Paused",
            "resume" when Status == "Paused" => "Pending",
            _ => throw new BusinessException(FileTaskErrorCodes.Conflict)
        };
        if (action == "cancel") _finishedAt = now;
        if (action == "retry")
        {
            if (LastError == FileTaskErrorCodes.Partial)
            {
                var progress = JsonSerializer.Deserialize<BatchProgress>(Progress!)!;
                _progress = JsonSerializer.Serialize(new BatchProgress(null, progress.Processed, progress.Failed, true));
            }
            _manualRetries++;
            _lastError = null;
            _finishedAt = null;
        }
        _availableAt = null;
        _leaseId = null;
    }

    public bool IsDirectoryDeletion() => Type == "BatchFiles" &&
        Progress?.StartsWith("DeleteDirectory", StringComparison.Ordinal) == true;

    public long DeletedCount() => IsDirectoryDeletion() && Progress!.StartsWith("DeleteDirectory:", StringComparison.Ordinal)
        ? long.Parse(Progress["DeleteDirectory:".Length..], System.Globalization.CultureInfo.InvariantCulture)
        : 0;
}
