using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Organizations;

public sealed class PositionTests
{
    public PositionTests()
    {
    }

    [Fact]
    public void Changing_a_post_preserves_direct_roles_until_the_member_leaves_that_department()
    {
        var tree = new OrganizationTree([]);
        var old = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var next = tree.Add(Guid.NewGuid(), "二厂", "工厂", null);
        var member = new UserMembership(Guid.NewGuid());
        var role = Guid.NewGuid();
        var manager = new Position(Guid.NewGuid(), old.Id, "主管", [role]);
        var employee = new Position(Guid.NewGuid(), next.Id, "员工", [Guid.NewGuid()]);
        member.Transfer(tree, [old.Id], old.Id, [manager]);
        var actor = Guid.NewGuid();
        var direct = ScopedRoleAssignment.Grant(Guid.NewGuid(), member, member.Version, old.Id, role, "查看",
            actor, "独立分配", DateTimeOffset.UnixEpoch);
        Assert.Equal([role], manager.RolesFor(member));

        member.Transfer(tree, [old.Id], old.Id, []);
        member.EndDepartedRoles([direct], actor, DateTimeOffset.UnixEpoch.AddHours(1));
        Assert.Empty(manager.RolesFor(member));
        Assert.Null(direct.RevokedAt);

        member.Transfer(tree, [next.Id], next.Id, [employee]);
        var when = DateTimeOffset.UnixEpoch.AddHours(2);
        member.EndDepartedRoles([direct], actor, when);
        Assert.Equal(when, direct.RevokedAt);
        Assert.Equal(old.Id, direct.OrganizationId);
        Assert.Equal(employee.RoleIds, employee.RolesFor(member));
    }

    [Fact]
    public void Role_removal_and_disabling_affect_every_holder_only_for_that_post()
    {
        var tree = new OrganizationTree([]);
        var org = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var common = Guid.NewGuid();
        var retained = Guid.NewGuid();
        var lead = new Position(Guid.NewGuid(), org.Id, "主管", [common, retained]);
        var other = new Position(Guid.NewGuid(), org.Id, "质检", [common]);
        var holders = new[] { new UserMembership(Guid.NewGuid()), new UserMembership(Guid.NewGuid()) };
        foreach (var member in holders)
        {
            member.Transfer(tree, [org.Id], org.Id, [lead, other]);
            member.Transfer(tree, [org.Id], org.Id, [lead, other, lead]);
            Assert.Equal([lead.Id, other.Id], member.PositionIds);
            Assert.Equal([common, retained], lead.RolesFor(member));
        }

        lead.SetRoles([retained], lead.Version);
        Assert.All(holders, member => Assert.Equal([retained], lead.RolesFor(member)));
        lead.Disable(lead.Version);
        foreach (var member in holders)
        {
            Assert.Empty(lead.RolesFor(member));
            Assert.Equal([common], other.RolesFor(member));
            Assert.Throws<Volo.Abp.BusinessException>(() => member.Transfer(tree, [org.Id], org.Id, [lead]));
        }
    }
}
