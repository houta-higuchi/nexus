using Nexus.Application.Authorization;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.Application.Tests.Authorization;

public sealed class MandatoryRowTests
{
    public MandatoryRowTests()
    {
    }

    [Fact]
    public void All_ranges_still_require_company_and_level_and_the_boundary_cannot_supply_a_missing_grant()
    {
        const string resource = "Product";
        var company = Guid.NewGuid();
        var other = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var data = new[] { new { company, level = 2 }, new { company, level = 3 }, new { company = other, level = 1 } }
            .AsQueryable();
        var snapshot = new RowAuthorization(actor, null, "Update", new()
        {
            [(resource, "Read", "List")] = (_, _) => true,
            [(resource, "Read", "Detail")] = (_, _) => true,
            [(resource, "Read", "Denied")] = (_, _) => false,
            [(resource, "Edit", "Save")] = (_, _) => true
        }, new() { [(resource, "Edit", "Save")] = ["quantity"] }, company, [company, other],
            mandatory: new() { [resource] = (id, level) => id == company && level <= 2 });
        foreach (var purpose in new[] { "List", "Detail", "Denied" })
        {
            var rows = snapshot.Filter(data, actor, null, resource, p => p.company, p => actor, purpose: purpose,
                company: p => p.company, level: p => p.level);
            if (purpose == "Denied") Assert.Empty(rows);
            else Assert.Equal(2, Assert.Single(rows).level);
        }
        Assert.Throws<AbpAuthorizationException>(() =>
            snapshot.Filter(data, actor, null, resource, p => p.company, p => actor, purpose: "List"));
        void Edit(int original, Guid target, int level) => snapshot.RequireChange(actor, null, resource, "Edit",
            company, actor, company, actor, ["quantity"], (company, original), (target, level));
        Edit(1, company, 2);
        Assert.Throws<AbpAuthorizationException>(() => Edit(1, company, 3));
        Assert.Throws<AbpAuthorizationException>(() => Edit(3, company, 1));
        Assert.Throws<AbpAuthorizationException>(() => Edit(1, other, 1));
    }

    [Fact]
    public void A_child_cannot_disclose_fields_without_the_authorized_parent_security_values()
    {
        var company = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var child = ("Part", "Read", "Contents");
        var snapshot = new RowAuthorization(actor, null, "Parts", new()
        {
            [child] = (_, _) => true,
            [("Product", "Read", "Contents")] = (_, _) => true
        }, fields: new()
        {
            [child] = new FieldPlan((_, _) => true, new() { ["name"] = FieldRead.For("ordinary", "plain") })
        }, parents: new() { ["Part"] = "Product" },
            mandatory: new() { ["Product"] = (id, level) => id == company && level <= 1 });

        object? Name((Guid, int)? parent) => snapshot.Project(actor, null, child, company, actor,
            new() { ["name"] = "组件" }, parent).Fields["name"];
        Assert.Equal("组件", Name((company, 1)));
        Assert.Throws<AbpAuthorizationException>(() => Name(null));
        Assert.Throws<AbpAuthorizationException>(() => Name((company, 2)));
        Assert.Throws<AbpAuthorizationException>(() => Name((Guid.NewGuid(), 1)));
    }
}
