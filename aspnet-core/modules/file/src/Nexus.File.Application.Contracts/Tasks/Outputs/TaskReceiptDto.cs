namespace Nexus.File.Tasks;

public sealed class TaskReceiptDto
{
    private readonly Guid _taskId;

    public TaskReceiptDto(Guid taskId)
    {
        _taskId = taskId;
    }

    public Guid TaskId
    {
        get { return _taskId; }
    }
}
