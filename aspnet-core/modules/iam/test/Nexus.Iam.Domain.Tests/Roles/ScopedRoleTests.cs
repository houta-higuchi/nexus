using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Roles;

public sealed class ScopedRoleTests
{
    public ScopedRoleTests()
    {
    }

    [Fact]
    public void Delegation_requires_a_complete_increasing_interval()
    {
        var now = DateTimeOffset.UnixEpoch;
        foreach (var end in new DateTimeOffset?[] { null, now, now.AddDays(-1), now.AddTicks(1) })
            Assert.Throws<Volo.Abp.BusinessException>(() => new AdminDelegation(Guid.NewGuid(),
                [], [], [], [], [], [], now, end, 1));
    }

    [Fact]
    public void All_data_stays_inside_the_assignment_that_granted_the_operation()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        RoleScope[] sources = [
            new RoleScope("Products", first, "Product", "Edit", "Target"),
            new RoleScope("Products", second, "Product", "View", "Target")
        ];

        Assert.Equal([first], RoleScope.Resolve(sources, "Products", "Product", "Edit", "Target"));
        Assert.Equal([second], RoleScope.Resolve(sources, "Products", "Product", "View", "Target"));
    }

    [Fact]
    public void Intersect_each_assignment_before_union_and_never_restore_revoked_sources_by_selection()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var authorized = new RoleScope("Orders", first, "Order", "View", "List");
        var incompatible = new RoleScope("Orders", second, "Order", "View", "List", [first]);
        var otherPurpose = new RoleScope("Orders", second, "Order", "View", "Export");
        var independent = new RoleScope("Orders", null, "Order", "View", "List", [second]);

        Guid?[] List(RoleScope[] sources, Guid? selected = null) =>
            RoleScope.Resolve(sources, "Orders", "Order", "View", "List", selected);

        Assert.Equal([first], List([authorized, incompatible, otherPurpose]));
        Assert.Equal([first, second], List([authorized, independent]));
        Assert.Equal([second], List([independent, incompatible]));
        Assert.Equal([second], List([authorized, independent], second));
        Assert.Empty(List([independent], first));
        Assert.Empty(List([authorized, independent], Guid.NewGuid()));
        var global = new RoleScope("Orders", null, "Order", "View", "List");
        Assert.Equal([second], List([global], second));
        Assert.Equal([null], List([global]));
    }
}
