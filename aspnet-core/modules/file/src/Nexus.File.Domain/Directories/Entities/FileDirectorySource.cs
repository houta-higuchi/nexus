using Volo.Abp.Domain.Entities;

namespace Nexus.File.Directories;

public class FileDirectorySource : Entity<Guid>
{
    private Guid _fileDirectoryId;
    private Guid? _ruleId;
    private string _sourceType;

    public FileDirectorySource(Guid id, Guid fileDirectoryId, Guid? ruleId) : base(id)
    {
        _fileDirectoryId = fileDirectoryId;
        _ruleId = ruleId;
        _sourceType = ruleId.HasValue ? "ArchiveRule" : "Manual";
    }

    public Guid FileDirectoryId
    {
        get { return _fileDirectoryId; }
        private set { _fileDirectoryId = value; }
    }

    public Guid? RuleId
    {
        get { return _ruleId; }
        private set { _ruleId = value; }
    }

    public string SourceType
    {
        get { return _sourceType; }
        private set { _sourceType = value; }
    }
}
