namespace Nexus.Sample.IntegrationTests.Products;

public sealed class ProductDto
{
    private readonly Guid _id;
    private readonly string _name;

    public ProductDto(Guid id, string name)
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
