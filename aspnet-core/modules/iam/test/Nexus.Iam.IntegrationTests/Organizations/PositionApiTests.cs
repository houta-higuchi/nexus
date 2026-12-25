using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Organizations;

public sealed class PositionApiTests
{
    public PositionApiTests()
    {
    }

    [Fact]
    public async Task Positions_follow_membership_and_changes_are_visible_without_reissuing_a_session()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var employee = (await fixture.LoginAsync()).Api;
        const string orgs = "/api/iam/organizations";
        const string posts = orgs + "/positions";
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(posts)).StatusCode);
        var user = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"{orgs}/members/{user}";
        (await admin.PostAsJsonAsync(orgs, new { name = "总部", kind = "公司" })).EnsureSuccessStatusCode();
        var org = (await admin.GetFromJsonAsync<JsonElement[]>(orgs))![0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "主管", permissions = new[] { "IAM.Audit" }
        })).EnsureSuccessStatusCode();
        var roles = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles");
        Guid Role(string name) => roles!.Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        Task<HttpResponseMessage> AddAsync(string role) =>
            admin.PostAsJsonAsync(posts, new { organizationId = org, name = "部门主管", roleIds = new[] { Role(role) } });
        Assert.Equal(HttpStatusCode.Conflict, (await AddAsync("系统管理员")).StatusCode);
        (await AddAsync("主管")).EnsureSuccessStatusCode();
        var post = Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>(posts))!).GetProperty("id").GetGuid();
        var transfer = new
        {
            membership = new { organizationIds = new[] { org }, primaryId = org, version = 0 },
            positionIds = new[] { post }
        };
        (await admin.PutAsJsonAsync(member + "/transfer", transfer)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(member + "/transfer", transfer)).StatusCode);
        async Task<bool> HasAuditAsync() =>
            (await employee.GetFromJsonAsync<JsonElement>("/api/iam/role-scopes"))
                .GetProperty("permissions").TryGetProperty("IAM.Audit", out _);
        Assert.True(await HasAuditAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/iam/audit")).StatusCode);
        var change = $"{posts}/{post}/roles";
        (await admin.PutAsJsonAsync(change, new { version = 1, roleIds = Array.Empty<Guid>() })).EnsureSuccessStatusCode();
        Assert.False(await HasAuditAsync());
        (await admin.PutAsJsonAsync(change, new { version = 2, roleIds = new[] { Role("主管") } })).EnsureSuccessStatusCode();
        Assert.True(await HasAuditAsync());
        (await admin.PutAsJsonAsync(member, new { version = 1, organizationIds = Array.Empty<Guid>(), primaryId = (Guid?)null }))
            .EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync(member, new { version = 2, organizationIds = new[] { org }, primaryId = org }))
            .EnsureSuccessStatusCode();
        Assert.False(await HasAuditAsync());
        (await admin.PutAsJsonAsync(member + "/transfer", transfer with
        {
            membership = transfer.membership with { version = 3 }
        })).EnsureSuccessStatusCode();
        Assert.True(await HasAuditAsync());
        (await admin.PutAsJsonAsync($"{posts}/{post}/disable", new { version = 3 })).EnsureSuccessStatusCode();
        Assert.False(await HasAuditAsync());
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, e => e.GetProperty("action").GetString() == "PositionDisabled" &&
            e.GetProperty("target").GetString() == post.ToString());
    }
}
