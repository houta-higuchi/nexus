namespace Nexus.File.Tags;

public sealed class FileTagDto
{
    private readonly Guid _tagId;
    private readonly string _name;
    private readonly string _type;
    private readonly Guid? _tagValueId;
    private readonly string? _value;
    private readonly bool _isEnabled;

    public FileTagDto(Guid tagId, string name, string type, Guid? tagValueId, string? value, bool isEnabled)
    {
        _tagId = tagId;
        _name = name;
        _type = type;
        _tagValueId = tagValueId;
        _value = value;
        _isEnabled = isEnabled;
    }

    public Guid TagId
    {
        get { return _tagId; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string Type
    {
        get { return _type; }
    }

    public Guid? TagValueId
    {
        get { return _tagValueId; }
    }

    public string? Value
    {
        get { return _value; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
    }
}
