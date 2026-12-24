namespace Nexus.File.Tags;

public sealed class TagDto
{
    private readonly Guid _id;
    private readonly string _name;
    private readonly string _type;
    private readonly bool _isEnabled;

    public TagDto(Guid id, string name, string type, bool isEnabled)
    {
        _id = id;
        _name = name;
        _type = type;
        _isEnabled = isEnabled;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }

    public string Type
    {
        get { return _type; }
    }

    public bool IsEnabled
    {
        get { return _isEnabled; }
    }
}
