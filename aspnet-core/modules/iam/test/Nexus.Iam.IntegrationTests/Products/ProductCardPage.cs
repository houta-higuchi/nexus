using System.Text.Json.Serialization;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductCardPage
{
    private readonly int total;
    private readonly ProductCard[] items;
    private readonly string[] costQueries;
    private readonly decimal? costTotal;
    private readonly int? costGroupCount;

    public ProductCardPage(int total, ProductCard[] items, string[] costQueries, decimal? costTotal, int? costGroupCount)
    {
        this.total = total;
        this.items = items;
        this.costQueries = costQueries;
        this.costTotal = costTotal;
        this.costGroupCount = costGroupCount;
    }

    public int Total { get { return total; } }
    public ProductCard[] Items { get { return items; } }
    public string[] CostQueries { get { return costQueries; } }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public decimal? CostTotal { get { return costTotal; } }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? CostGroupCount { get { return costGroupCount; } }
}
