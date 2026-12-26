using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

[PermissionResource("OrderingCustomer", "下单客户", "controlled")]
internal sealed class OrderingCustomer
{
    private readonly int _id;
    private readonly string _code;
    private readonly string _name;
    private readonly string _address;
    private readonly Guid _organizationId;
    private readonly Guid _ownerId;
    private readonly Guid? _tenantId;

    public OrderingCustomer(int id, string code, string name, string address, Guid organizationId, Guid ownerId, Guid? tenantId)
    {
        _id = id;
        _code = code;
        _name = name;
        _address = address;
        _organizationId = organizationId;
        _ownerId = ownerId;
        _tenantId = tenantId;
    }

    public int Id { get { return _id; } }
    [PermissionField("code", "ordinary")]
    public string Code { get { return _code; } }
    [PermissionField("name", "ordinary")]
    public string Name { get { return _name; } }
    [PermissionField("address", "ordinary")]
    public string Address { get { return _address; } }
    public Guid OrganizationId { get { return _organizationId; } }
    public Guid OwnerId { get { return _ownerId; } }
    public Guid? TenantId { get { return _tenantId; } }
}
