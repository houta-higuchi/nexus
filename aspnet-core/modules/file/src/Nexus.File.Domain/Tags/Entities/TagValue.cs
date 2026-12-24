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
    private string _value;

    private TagValue()
    {
        _value = null!;
    }

    public TagValue(Guid id, Tag category, string value) : base(id)
    {
        category.ValidateValue(value);
        _tagId = category.Id;
        _value = value;
    }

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
