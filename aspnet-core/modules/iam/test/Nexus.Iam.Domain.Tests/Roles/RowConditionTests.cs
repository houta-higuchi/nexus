using System.Text.Json;
using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Nexus.TestBase.Timing;
using Xunit;

namespace Nexus.Iam.Domain.Tests.Roles;

public sealed class RowConditionTests
{
    public RowConditionTests()
    {
    }

    [Fact]
    public void Saved_business_references_compare_the_exact_project_and_factory()
    {
        var factory = Guid.NewGuid();
        var project = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var context = new RowContext(actor, null, [], new TestClock());
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>($$"""
            {"type":"and","children":[
                {"type":"comparison","field":"organizationId","operator":"eq","value":"{{factory}}"},
                {"type":"comparison","field":"projectId","operator":"eq","value":"{{project}}"}
            ]}
            """));
        var matches = rule.BindProject(context, null).Compile();
        Assert.True(matches(factory, actor, project, false));
        Assert.False(matches(factory, actor, Guid.NewGuid(), true));
        Assert.False(matches(Guid.NewGuid(), actor, project, true));
    }

    [Fact]
    public void Personal_or_current_project_member_is_still_limited_to_the_assignment_tree()
    {
        var tree = new OrganizationTree([]);
        var first = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var second = tree.Add(Guid.NewGuid(), "二厂", "工厂", null);
        var actor = Guid.NewGuid();
        var other = Guid.NewGuid();
        var project = Guid.NewGuid();
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>("""
            {"type":"or","children":[
                {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                {"type":"relation","name":"projectMember"}
            ]}
            """));
        var context = new RowContext(actor, first.Id, [first, second], new TestClock());
        var matches = rule.BindProject(context, first.Id).Compile();
        Assert.True(matches(first.Id, actor, project, false));
        Assert.True(matches(first.Id, other, project, true));
        Assert.False(matches(first.Id, other, project, false));
        Assert.False(matches(first.Id, other, Guid.Empty, true));
        Assert.False(matches(second.Id, other, project, true));
        Assert.False(matches(second.Id, actor, project, true));
        Assert.Throws<Volo.Abp.BusinessException>(() => rule.Bind(context, first.Id));
    }

    [Fact]
    public void Nested_groups_bind_per_assignment_and_require_a_factory_even_for_personal_rows()
    {
        var tree = new OrganizationTree([]);
        var first = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var second = tree.Add(Guid.NewGuid(), "二厂", "工厂", null);
        var team = tree.Add(Guid.NewGuid(), "车间", "车间", first.Id);
        var orphan = tree.Add(Guid.NewGuid(), "独立部门", "部门", null);
        var actor = Guid.NewGuid();
        var other = Guid.NewGuid();
        var context = new RowContext(actor, first.Id, [first, second, team, orphan], new TestClock());
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>("""
            {"type":"and","children":[
                {"type":"comparison","field":"organization","operator":"eq","binding":"assignment"},
                {"type":"comparison","field":"organization","operator":"in","binding":"factory"},
                {"type":"or","children":[
                    {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                    {"type":"comparison","field":"organization","operator":"eq","binding":"primary"}
                ]}
            ]}
            """));
        var atFirst = rule.Bind(context, first.Id).Compile();
        var atSecond = rule.Bind(context, second.Id).Compile();
        Assert.True(atFirst(first.Id, other));
        Assert.False(atFirst(second.Id, actor));
        Assert.False(atSecond(second.Id, other));
        Assert.True(atSecond(second.Id, actor));
        Assert.False(atSecond(first.Id, actor));
        Assert.True(rule.Bind(context, team.Id).Compile()(team.Id, actor));
        Assert.False(rule.Bind(context, orphan.Id).Compile()(orphan.Id, actor));
        Assert.False(rule.Bind(context, null).Compile()(first.Id, actor));
    }

    [Fact]
    public void Business_midnight_changes_new_decisions_only_and_templates_do_not_capture_the_first_actor()
    {
        var clock = new TestClock(new DateTimeOffset(2026, 12, 24, 15, 59, 59, TimeSpan.Zero));
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var organization = Guid.NewGuid();
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>("""
            {"type":"and","children":[
                {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                {"type":"comparison","field":"businessDate","operator":"le","value":"2026-12-24"}
            ]}
            """));
        Func<Guid, Guid, bool> Decide(Guid actor) =>
            rule.Bind(new RowContext(actor, null, [], clock), null).Compile();
        var previous = Decide(first);
        Assert.True(previous(organization, first));
        Assert.False(Decide(second)(organization, first));
        Assert.True(Decide(second)(organization, second));
        clock.Elapsed = TimeSpan.FromSeconds(1);
        Assert.False(Decide(first)(organization, first));
        Assert.True(previous(organization, first));
    }

    [Fact]
    public void Protocol_bindings_keep_the_assignment_boundary_and_resolve_the_current_user_per_execution()
    {
        var tree = new OrganizationTree([]);
        var first = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var team = tree.Add(Guid.NewGuid(), "一车间", "车间", first.Id);
        var second = tree.Add(Guid.NewGuid(), "二厂", "工厂", null);
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>("""
            {"type":"or","children":[
                {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                {"type":"relation","name":"projectMember"}
            ]}
            """));
        foreach (var assignment in new[] { first, second })
        {
            var user = Guid.NewGuid();
            var context = new RowContext(user, first.Id, [first, team, second], new TestClock());
            var (condition, bindings) = rule.BindProtocol(context, assignment.Id);
            var children = condition.GetProperty("children");
            Assert.Equal("and", condition.GetProperty("type").GetString());
            Assert.Equal("organizationId", children[0].GetProperty("field").GetString());
            Assert.Equal("in", children[0].GetProperty("operator").GetString());
            var boundary = bindings.GetProperty(children[0].GetProperty("binding").GetString()!);
            Assert.Equal(assignment == first ? [first.Id, team.Id] : new[] { second.Id },
                boundary.GetProperty("values").Deserialize<Guid[]>()!);
            Assert.Equal("or", children[1].GetProperty("type").GetString());
            var match = children[1].GetProperty("children");
            Assert.Equal("projectMember", match[1].GetProperty("name").GetString());
            var me = bindings.GetProperty(match[0].GetProperty("binding").GetString()!);
            Assert.Equal("id", me.GetProperty("type").GetString());
            Assert.Equal([user], me.GetProperty("values").Deserialize<Guid[]>()!);
        }
    }
}
