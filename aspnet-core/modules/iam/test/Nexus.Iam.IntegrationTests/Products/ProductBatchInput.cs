using System.Text.Json.Serialization;

namespace Nexus.Iam.IntegrationTests.Products;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class ProductBatchInput
{
    private string[]? ids;
    private int? minQuantity;
    private ProductInput? changes;

    public ProductBatchInput()
    {
    }

    public string[]? Ids
    {
        get { return ids; }
        set { ids = value; }
    }

    public int? MinQuantity
    {
        get { return minQuantity; }
        set { minQuantity = value; }
    }

    public ProductInput? Changes
    {
        get { return changes; }
        set { changes = value; }
    }
}
