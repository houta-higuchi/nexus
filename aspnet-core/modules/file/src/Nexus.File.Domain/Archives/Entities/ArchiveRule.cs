using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Archives;

public class ArchiveRule : Entity<Guid>
{
    private string _name = null!;
    private Guid _rootDirectoryId;
    private bool _isEnabled;
    private long _revision = 1;
    private bool _deleting;

    private ArchiveRule()
    {
    }

    public ArchiveRule(Guid id, string name, Guid rootDirectoryId, bool isEnabled) : base(id)
    {
        _name = name;
        _rootDirectoryId = rootDirectoryId;
        _isEnabled = isEnabled;
    }

    public string Name
    {
        get { return _name; }
        private set { _name = value; }
    }

    public Guid RootDirectoryId
    {
        get { return _rootDirectoryId; }
        private set { _rootDirectoryId = value; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
        private set { _isEnabled = value; }
    }

    public long Revision
    {
        get { return _revision; }
        private set { _revision = value; }
    }

    public bool Deleting
    {
        get { return _deleting; }
        private set { _deleting = value; }
    }

    public void Configure(string name, Guid rootDirectoryId, bool enabled, long revision)
    {
        CheckRevision(revision);
        _name = name;
        _rootDirectoryId = rootDirectoryId;
        _isEnabled = enabled;
        Revise();
    }

    public void Delete(long revision)
    {
        CheckRevision(revision);
        _isEnabled = false;
        _deleting = true;
        Revise();
    }

    public void Revise() => _revision = checked(_revision + 1);

    private void CheckRevision(long revision)
    {
        if (Revision != revision || Deleting) throw new BusinessException(ArchiveErrorCodes.Conflict);
    }
}
