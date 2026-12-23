namespace Nexus.Sample.IntegrationTests.Categories;

public sealed class CategoryDto
{
    private readonly Guid _id;
    private readonly string _name;

    public CategoryDto(Guid id, string name)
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
