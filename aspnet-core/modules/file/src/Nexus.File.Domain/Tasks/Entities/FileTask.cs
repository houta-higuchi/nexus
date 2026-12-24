using Volo.Abp.Domain.Entities.Auditing;

namespace Nexus.File.Tasks;

public class FileTask : CreationAuditedAggregateRoot<Guid>
{
    private Guid _fileId;
    private string _type = null!;
    private string _status = null!;

    private FileTask()
    {
    }

    public FileTask(Guid id, Guid fileId) : base(id)
    {
        _fileId = fileId;
        _type = "Archive";
        _status = "Pending";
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
