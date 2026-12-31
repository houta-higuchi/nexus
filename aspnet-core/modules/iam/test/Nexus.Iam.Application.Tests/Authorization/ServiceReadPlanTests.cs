using System.Text.Json;
using Nexus.Application.Authorization;
using Nexus.Iam.Authorization;
using Nexus.Iam.Organizations;
using Nexus.Iam.Roles;
using Nexus.TestBase.Timing;
using Volo.Abp.Authorization;
using Xunit;

namespace Nexus.Iam.Application.Tests.Authorization;

public sealed class ServiceReadPlanTests
{
    public ServiceReadPlanTests()
    {
    }

    [Fact]
    public void Reject_missing_mapping_or_capability_even_if_another_branch_would_grant_access()
    {
        var tree = new OrganizationTree([]);
        var factory = tree.Add(Guid.NewGuid(), "一厂", "工厂", null);
        var context = new RowContext(Guid.NewGuid(), null, [factory], new TestClock());
        var rule = new RowCondition(JsonSerializer.Deserialize<JsonElement>("""
            {"type":"or","children":[
                {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                {"type":"relation","name":"projectMember"}
            ]}
            """));
        const string definition = """
            {"variables":["assignment","currentUser"],"resources":[{
                "code":"Order","classification":"controlled","organizationField":"organizationId",
                "relations":["projectMember"],"fields":[
                    {"code":"owner","type":"id"},{"code":"organizationId","type":"id"},
                    {"code":"projectId","type":"id"},{"code":"phone","type":"string","mask":"Phone"}
                ]
            }]}
            """;
        var use = JsonSerializer.Deserialize<JsonElement>("""
            {"resource":"Order","action":"Read","purpose":"List","fieldCeiling":{"phone":{"read":"plain","permissions":[]}}}
            """);
        var reads = new Dictionary<string, FieldRead> { ["phone"] = FieldRead.For("sensitive", "plain", "masked", "Phone") };
        string[] capabilities = ["and", "or", "comparison", "relation:projectMember", "mask:Phone"];
        JsonElement Bind(string manifest, IEnumerable<string> supported) =>
            ServiceReadPlan.Bind(JsonSerializer.Deserialize<JsonElement>(manifest), use, reads, rule, context, factory.Id, supported.ToHashSet());
        var plan = Bind(definition, capabilities);
        Assert.Equal("Read", plan.GetProperty("action").GetString());
        var phone = plan.GetProperty("branches")[0].GetProperty("fields").GetProperty("phone");
        Assert.Equal("masked", phone.GetProperty("read").GetString());
        Assert.Equal("Phone", phone.GetProperty("mask").GetString());
        foreach (var missing in capabilities)
            Assert.Throws<AbpAuthorizationException>(() => Bind(definition, capabilities.Except([missing])));
        foreach (var missing in new[] { "owner", "projectId", "currentUser", "assignment", "projectMember", "organizationId", "Phone" })
            Assert.Throws<AbpAuthorizationException>(() => Bind(definition.Replace(missing, "unknown"), capabilities));
    }
}
