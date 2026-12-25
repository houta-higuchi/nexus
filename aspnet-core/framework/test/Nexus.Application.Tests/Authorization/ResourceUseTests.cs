using Nexus.Application.Authorization;
using Nexus.Domain.Shared.Authorization;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.Application.Tests.Authorization;

public sealed class ResourceUseTests
{
    public ResourceUseTests()
    {
    }

    [PermissionResource("Customer", "客户", "controlled")]
    private sealed class Customer
    {
        public Customer()
        {
        }
    }

    [Fact]
    public void An_undeclared_resource_or_purpose_cannot_borrow_another_grant()
    {
        var actor = Guid.NewGuid();
        var customers = new[] { new Customer() }.AsQueryable();
        var rows = new RowAuthorization(actor, null, "Order.Create", new()
        {
            [("Customer", "Read", "Summary")] = (_, _) => true,
            [("Product", "Read", "Detail")] = (_, _) => true,
            [("Part", "Read", "Detail")] = (_, _) => true
        }, parents: new() { ["Part"] = "Product" });

        IQueryable<Customer> Query(string resource, string purpose) =>
            rows.Filter(customers, actor, null, resource, _ => Guid.Empty, _ => actor, "Read", purpose);

        Assert.Single(Query("Customer", "Summary"));
        Assert.Throws<AbpAuthorizationException>(() => Query("Customer", "Detail"));
        Assert.Throws<AbpAuthorizationException>(() => Query("Part", "Detail"));
        Assert.Throws<AbpAuthorizationException>(() => Query("Product", "Detail"));
    }

    [Fact]
    public void Child_field_grants_cannot_expose_rows_outside_the_parent_use()
    {
        var actor = Guid.NewGuid();
        var visible = Guid.NewGuid();
        var use = ("Part", "Read", "Contents");
        var rows = new RowAuthorization(actor, null, "Product.Parts", new()
        {
            [("Product", "Read", "Contents")] = (org, _) => org == visible,
            [use] = (_, _) => true
        }, fields: new()
        {
            [use] = new FieldPlan((_, _) => true, new() { ["label"] = FieldRead.For("ordinary", "plain") })
        }, parents: new() { ["Part"] = "Product" });

        Dictionary<string, object?> Project(Guid org) =>
            rows.Project(actor, null, use, org, actor, new() { ["label"] = "明细" }).Fields;

        Assert.Equal("明细", Project(visible)["label"]);
        Assert.Throws<AbpAuthorizationException>(() => Project(Guid.NewGuid()));
    }
}
