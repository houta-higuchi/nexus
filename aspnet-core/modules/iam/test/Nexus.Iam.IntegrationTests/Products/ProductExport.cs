namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductExport
{
    private readonly string[] fields;
    private readonly ProductFields[] items;

    public ProductExport(string[] fields, ProductFields[] items)
    {
        this.fields = fields;
        this.items = items;
    }

    public string[] Fields { get { return fields; } }
    public int Total { get { return items.Length; } }
    public ProductFields[] Items { get { return items; } }
}
