namespace Nexus.File.Directories;

public sealed class DirectoryDeletionDto
{
    private readonly string _status;
    private readonly Guid? _taskId;

    public DirectoryDeletionDto(string status, Guid? taskId)
    {
        _status = status;
        _taskId = taskId;
    }

    public string Status
    {
        get { return _status; }
    }

    public Guid? TaskId
    {
        get { return _taskId; }
    }
}
