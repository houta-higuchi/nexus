using Volo.Abp.Domain.Entities;

namespace Nexus.File.Directories;

public class FileDirectory : Entity<Guid>
{
    private Guid _fileId;
    private Guid _directoryId;

    public FileDirectory(Guid id, Guid fileId, Guid directoryId) : base(id)
    {
        _fileId = fileId;
        _directoryId = directoryId;
    }

    public Guid FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public Guid DirectoryId
    {
        get { return _directoryId; }
        private set { _directoryId = value; }
    }
}
