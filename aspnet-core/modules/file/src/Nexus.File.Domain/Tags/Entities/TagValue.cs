using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Domain.Entities;

namespace Nexus.File.Tags;

public class TagValue : Entity<Guid>
{
    private bool _isEnabled = true;

    public bool IsEnabled
    {
        get { return _isEnabled; }
        private set { _isEnabled = value; }
    }

    private string _type = "Category";

    public string Type
    {
        get { return _type; }
        private set { _type = value; }
    }

    private Guid _tagId;
    private Guid? _scopeId;
    private string _value;

    private TagValue()
    {
        _value = null!;
    }

    public TagValue(Guid id, Tag category, string value, Guid? scopeId = null) : base(id)
    {
        category.ValidateValue(value);
        if (category.Type != "Category" || scopeId == Guid.Empty) throw new BusinessException(TagErrorCodes.Invalid);
        _scopeId = scopeId;
        _tagId = category.Id;
        _value = value;
    }

    public Guid? ScopeId
    {
        get { return _scopeId; }
        private set { _scopeId = value; }
    }

    public (Guid TagId, Guid? ScopeId, string Value) Identity() => (TagId, ScopeId, Value);

    public void SetEnabled(bool enabled)
    {
        _isEnabled = enabled;
    }

    public Guid TagId
    {
        get { return _tagId; }
        private set { _tagId = value; }
    }

    public string Value
    {
        get { return _value; }
        private set { _value = value; }
    }
}
