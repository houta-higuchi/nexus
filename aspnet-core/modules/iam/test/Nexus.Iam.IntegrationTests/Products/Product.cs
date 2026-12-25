using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

[PermissionResource("Product", "商品", "controlled")]
internal sealed class Product
{
    private readonly decimal? _costAmount;
    private readonly string? _customerPhone;
    private readonly string _name;
    private Guid _organizationId;
    private readonly Guid _ownerId;
    private readonly Guid _projectId;
    private readonly int _level;
    private int _quantity;
    private readonly Guid? _tenantId;

    public Product(string name, Guid organizationId, Guid ownerId, int quantity, Guid? tenantId = null,
        decimal? costAmount = null, string? customerPhone = null, int level = 0, Guid projectId = default)
    {
        _costAmount = costAmount;
        _customerPhone = customerPhone;
        _name = name;
        _level = level;
        _organizationId = organizationId;
        _ownerId = ownerId;
        _projectId = projectId;
        _quantity = quantity;
        _tenantId = tenantId;
    }

    [PermissionField("costAmount", "controlled")]
    public decimal? CostAmount { get { return _costAmount; } }
    [PermissionField("customerPhone", "sensitive", "Phone")]
    public string? CustomerPhone { get { return _customerPhone; } }

    [PermissionField("name", "ordinary")]
    public string Name { get { return _name; } }
    [PermissionField("organizationId", "controlled")]
    public Guid OrganizationId { get { return _organizationId; } }
    [PermissionField("projectId", "controlled")]
    public Guid ProjectId { get { return _projectId; } }
    public int Level { get { return _level; } }
    [PermissionField("owner", "protected")]
    public Guid OwnerId { get { return _ownerId; } }
    public Guid? TenantId { get { return _tenantId; } }
    [PermissionField("quantity", "ordinary")]
    public int Quantity { get { return _quantity; } }

    public void SetQuantity(int quantity) => _quantity = quantity;

    public void Transfer(Guid organizationId) => _organizationId = organizationId;
}
