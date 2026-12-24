using Volo.Abp.Domain.Entities;

namespace Nexus.File.Archives;

public class ArchiveRuleDirectory : Entity
{
    private Guid _ruleId;
    private Guid _directoryId;
    private long _uses;

    private ArchiveRuleDirectory()
    {
    }

    public ArchiveRuleDirectory(Guid ruleId, Guid directoryId, long uses)
    {
        _ruleId = ruleId;
        _directoryId = directoryId;
        _uses = uses;
    }

    public Guid RuleId
    {
        get { return _ruleId; }
        private set { _ruleId = value; }
    }

    public Guid DirectoryId
    {
        get { return _directoryId; }
        private set { _directoryId = value; }
    }

    public long Uses
    {
        get { return _uses; }
        private set { _uses = value; }
    }

    public override object[] GetKeys() => [RuleId, DirectoryId];
}
