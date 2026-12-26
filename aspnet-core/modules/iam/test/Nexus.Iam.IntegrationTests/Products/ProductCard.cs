using System.Text.Json.Serialization;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductCard
{
    private readonly Dictionary<string, object?> fields;
    private readonly string[] allowedActions;

    public ProductCard() : this([], [])
    {
    }

    public ProductCard(Dictionary<string, object?> fields, string[] allowedActions)
    {
        this.fields = fields;
        this.allowedActions = allowedActions;
    }

    [JsonExtensionData]
    public Dictionary<string, object?> Fields { get { return fields; } }
    public string[] AllowedActions { get { return allowedActions; } }
}
