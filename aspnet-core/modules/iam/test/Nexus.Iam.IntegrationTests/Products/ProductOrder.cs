using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

[PermissionResource("ProductOrder", "商品订单", "controlled")]
internal sealed class ProductOrder
{
    private readonly string _number;
    private readonly int _customerId;
    private readonly Guid _organizationId;
    private readonly Guid _ownerId;
    private readonly Guid? _tenantId;

    public ProductOrder(string number, int customerId, Guid organizationId, Guid ownerId, Guid? tenantId)
    {
        _number = number;
        _customerId = customerId;
        _organizationId = organizationId;
        _ownerId = ownerId;
        _tenantId = tenantId;
    }

    [PermissionField("number", "ordinary")]
    public string Number { get { return _number; } }
    [PermissionField("customerId", "ordinary")]
    public int CustomerId { get { return _customerId; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid OwnerId { get { return _ownerId; } }
    public Guid? TenantId { get { return _tenantId; } }
}
