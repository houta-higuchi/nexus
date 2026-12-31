using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

[PermissionResource("ProductPart", "商品明细", "inherited", "Product",
    ForeignKey = nameof(ProductName), ParentKey = nameof(Product.Name))]
internal sealed class ProductPart
{
    private readonly int _id;
    private readonly string _productName;
    private readonly string _label;
    private readonly Guid? _tenantId;

    public ProductPart(int id, string productName, string label, Guid? tenantId = null)
    {
        _id = id;
        _productName = productName;
        _label = label;
        _tenantId = tenantId;
    }

    public int Id { get { return _id; } }
    public string ProductName { get { return _productName; } }
    [PermissionField("label", "ordinary")]
    public string Label { get { return _label; } }
    public Guid? TenantId { get { return _tenantId; } }
}
