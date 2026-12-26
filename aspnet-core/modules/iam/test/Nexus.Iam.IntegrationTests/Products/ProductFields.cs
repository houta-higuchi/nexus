using System.Text.Json.Serialization;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductFields
{
    private Dictionary<string, object?> fields;

    public ProductFields() : this([])
    {
    }

    public ProductFields(Dictionary<string, object?> fields)
    {
        this.fields = fields;
    }

    [JsonExtensionData]
    public Dictionary<string, object?> Fields
    {
        get { return fields; }
        set { fields = value; }
    }
}
