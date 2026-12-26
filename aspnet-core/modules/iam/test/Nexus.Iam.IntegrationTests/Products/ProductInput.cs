using System.Text.Json;
using System.Text.Json.Serialization;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductInput
{
    private Dictionary<string, JsonElement> fields = new Dictionary<string, JsonElement>();

    public ProductInput()
    {
    }

    [JsonExtensionData]
    public Dictionary<string, JsonElement> Fields
    {
        get { return fields; }
        set { fields = value; }
    }

    internal string Name() => RequiredText("name");

    internal string Code()
    {
        var code = RequiredText("code");
        return code.Length <= 64 ? code : throw new BusinessException(IamErrorCodes.InvalidRequest);
    }

    private string RequiredText(string field)
    {
        var value = fields.GetValueOrDefault(field);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw new BusinessException(IamErrorCodes.InvalidRequest);
        return value.GetString()!;
    }

    internal int Quantity()
    {
        var value = fields.GetValueOrDefault("quantity");
        return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var quantity)
            ? quantity : throw new BusinessException(IamErrorCodes.InvalidRequest);
    }

    internal Guid Destination()
    {
        var value = fields.GetValueOrDefault("organizationId");
        return value.ValueKind == JsonValueKind.String && value.TryGetGuid(out var destination)
            ? destination : throw new BusinessException(IamErrorCodes.InvalidRequest);
    }
}
