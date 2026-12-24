using Volo.Abp.Domain.Entities;

namespace Nexus.File.Tasks;

public class TaskFailure : Entity
{
    private readonly Guid _taskId;
    private readonly Guid _fileId;
    private string _error;

    public TaskFailure(Guid taskId, Guid fileId, string error)
    {
        _taskId = taskId;
        _fileId = fileId;
        _error = error;
    }

    public Guid TaskId
    {
        get { return _taskId; }
    }

    public Guid FileId
    {
        get { return _fileId; }
    }

    public string Error
    {
        get { return _error; }
        private set { _error = value; }
    }

    public void Update(string error) => _error = error;

    public override object[] GetKeys() => [TaskId, FileId];
}
