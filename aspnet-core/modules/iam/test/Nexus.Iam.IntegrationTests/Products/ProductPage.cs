namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductPage
{
    private readonly int _total;
    private readonly int _sum;
    private readonly string[] _items;

    public ProductPage(int total, int sum, string[] items)
    {
        _total = total;
        _sum = sum;
        _items = items;
    }

    public int Total { get { return _total; } }
    public int Sum { get { return _sum; } }
    public string[] Items { get { return _items; } }
}
