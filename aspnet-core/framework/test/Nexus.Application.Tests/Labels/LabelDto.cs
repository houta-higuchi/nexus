namespace Nexus.Application.Tests.Labels;

public sealed class LabelDto
{
    private readonly Guid _id;
    private readonly string _name;

    public LabelDto(Guid id, string name)
    {
        _id = id;
        _name = name;
    }

    public Guid Id
    {
        get { return _id; }
    }

    public string Name
    {
        get { return _name; }
    }
}
