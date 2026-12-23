using System.ComponentModel.DataAnnotations;

namespace Nexus.Sample.IntegrationTests.Products;

public sealed class CreateProductInput
{
    private readonly string _name;

    public CreateProductInput(string name)
    {
        _name = name;
    }

    [Required, MaxLength(80)]
    public string Name
    {
        get { return _name; }
    }
}
