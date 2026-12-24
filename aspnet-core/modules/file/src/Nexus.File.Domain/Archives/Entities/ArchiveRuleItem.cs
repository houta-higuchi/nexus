using Volo.Abp.Domain.Entities;

namespace Nexus.File.Archives;

public class ArchiveRuleItem : Entity
{
    private Guid _ruleId;
    private int _sortOrder;
    private Guid _tagId;

    private ArchiveRuleItem()
    {
    }

    public ArchiveRuleItem(Guid ruleId, int sortOrder, Guid tagId)
    {
        _ruleId = ruleId;
        _sortOrder = sortOrder;
        _tagId = tagId;
    }

    public Guid RuleId
    {
        get { return _ruleId; }
        private set { _ruleId = value; }
    }

    public int SortOrder
    {
        get { return _sortOrder; }
        private set { _sortOrder = value; }
    }

    public Guid TagId
    {
        get { return _tagId; }
        private set { _tagId = value; }
    }

    public override object[] GetKeys() => [RuleId, SortOrder];

    public void ReplaceTag(Guid targetId) => _tagId = targetId;
}
