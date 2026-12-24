namespace Nexus.File.Tags;

public sealed class TagValueDto
{
    private readonly Guid _id;
    private readonly Guid _tagId;
    private readonly string _value;
    private readonly bool _isEnabled;

    public TagValueDto(Guid id, Guid tagId, string value, bool isEnabled)
    {
        _id = id;
        _tagId = tagId;
        _value = value;
        _isEnabled = isEnabled;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public string Value
    {
        get { return _value; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
    }
}
