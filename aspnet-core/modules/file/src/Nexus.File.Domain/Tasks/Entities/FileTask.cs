using System.Text.Json;
using Nexus.File.Archives;
using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Tasks;

public class FileTask : CreationAuditedAggregateRoot<Guid>
{
    private Guid _fileId;
    private string _type = null!;
    private string _status = null!;

    private Guid? _leaseId;
    private DateTime? _availableAt;
    private string? _progress;
    private int _retryCount;
    private string? _lastError;

    private FileTask()
    {
    }

    public FileTask(Guid id, Guid fileId, FileTaskGroup group = FileTaskGroup.Archive) : base(id)
    {
        _fileId = fileId;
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

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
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
}
