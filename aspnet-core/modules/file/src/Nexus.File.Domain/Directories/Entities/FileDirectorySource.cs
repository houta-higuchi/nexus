using Volo.Abp.Domain.Entities;

namespace Nexus.File.Directories;

public class FileDirectorySource : Entity<Guid>
{
    private Guid _fileDirectoryId;
    private Guid? _fileId;
    private Guid[]? _path;

    public Guid? FileId
    {
        get { return _fileId; }
        private set { _fileId = value; }
    }

    public Guid[]? Path
    {
        get { return _path; }
        private set { _path = value; }
    }

    private Guid? _ruleId;
    private string _sourceType;

    public FileDirectorySource(Guid id, Guid fileDirectoryId, Guid? ruleId, Guid? fileId) : base(id)
    {
        _fileDirectoryId = fileDirectoryId;
        _ruleId = ruleId;
        _fileId = fileId;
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
