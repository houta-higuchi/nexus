using Nexus.Iam.Organizations;
using Volo.Abp;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Organizations;

public sealed class OrganizationTests
{
    public OrganizationTests()
    {
    }

    [Fact]
    public void Moving_a_branch_rejects_self_and_descendant_without_changing_the_tree()
    {
        var tree = new OrganizationTree([]);
        var group = tree.Add(Guid.NewGuid(), "北方集团", "集团", null);
        var company = tree.Add(Guid.NewGuid(), "北方机械", "公司", group.Id);
        var factory = tree.Add(Guid.NewGuid(), "一厂", "工厂", company.Id);
        var team = tree.Add(Guid.NewGuid(), "甲班", "班组", factory.Id);

        Assert.Throws<BusinessException>(() => tree.Move(company.Id, company.Id));
        Assert.Throws<BusinessException>(() => tree.Move(company.Id, team.Id));
        Assert.Null(group.ParentId);
        Assert.Equal(group.Id, company.ParentId);
        Assert.Equal(company.Id, factory.ParentId);
        Assert.Equal(factory.Id, team.ParentId);

        tree.Move(factory.Id, group.Id);
        Assert.Equal(group.Id, factory.ParentId);
        Assert.Equal(factory.Id, team.ParentId);
    }

    [Fact]
    public void Membership_requires_one_active_primary_and_preserves_other_assignments()
    {
        var tree = new OrganizationTree([]);
        var first = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var second = tree.Add(Guid.NewGuid(), "二厂", "工厂", null);
        var inactive = tree.Add(Guid.NewGuid(), "三厂", "工厂", null);
        tree.Disable(inactive.Id, hasMembers: false);
        var member = new UserMembership(Guid.NewGuid());
        member.Assign(tree, [first.Id, second.Id], first.Id);
        Assert.Equal(first.Id, member.PrimaryId);
        Assert.Equal([first.Id, second.Id], member.OrganizationIds);

        Assert.Throws<BusinessException>(() => member.Assign(tree, [first.Id, second.Id], null));
        Assert.Throws<BusinessException>(() => member.Assign(tree, [first.Id], second.Id));
        Assert.Throws<BusinessException>(() => member.Assign(tree, [first.Id, inactive.Id], inactive.Id));
        Assert.Throws<BusinessException>(() => tree.Disable(first.Id, hasMembers: true));
        Assert.Equal(first.Id, member.PrimaryId);
        Assert.Equal([first.Id, second.Id], member.OrganizationIds);

        member.Assign(tree, [first.Id, second.Id], second.Id);
        Assert.Equal(second.Id, member.PrimaryId);
        member.Assign(tree, [], null);
        Assert.Empty(member.OrganizationIds);
        Assert.Null(member.PrimaryId);
    }
}
