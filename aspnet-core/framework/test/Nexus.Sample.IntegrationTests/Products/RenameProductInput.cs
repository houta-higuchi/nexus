using System.ComponentModel.DataAnnotations;

namespace Nexus.Sample.IntegrationTests.Products;

public sealed class RenameProductInput
{
    private readonly string _name;

    public RenameProductInput(string name)
    {
        _name = name;
    }

    [Required, MaxLength(80)]
    public string Name
    {
        get { return _name; }
    }
}
