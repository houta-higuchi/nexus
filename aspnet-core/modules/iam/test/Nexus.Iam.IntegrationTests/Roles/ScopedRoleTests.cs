using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Authorization;
using Nexus.Iam.EntityFrameworkCore.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Fixtures;
using Volo.Abp.EventBus.Distributed;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class ScopedRoleTests
{
    public ScopedRoleTests()
    {
    }

    [Fact]
    public async Task Role_assignments_follow_membership_and_selection_without_upgrading_global_permissions()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var manager = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var employee = (await fixture.LoginAsync()).Api;
        const string organizations = "/api/iam/organizations";
        const string scopes = "/api/iam/role-scopes";
        var user = (await manager.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"{organizations}/members/{user}";
        var path = $"{member}/roles";
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync(path)).StatusCode);

        foreach (var name in new[] { "一厂", "二厂" })
            (await manager.PostAsJsonAsync(organizations, new { name, kind = "工厂" })).EnsureSuccessStatusCode();
        var nodes = (await manager.GetFromJsonAsync<JsonElement>(organizations)).GetProperty("items").EnumerateArray().ToArray();
        var first = nodes![0].GetProperty("id").GetGuid();
        var second = nodes[1].GetProperty("id").GetGuid();
        var both = new[] { first, second };
        async Task AssignAsync(int version, Guid primaryId, Guid[] organizationIds) =>
            (await manager.PutAsJsonAsync(member, new { primaryId, organizationIds, version })).EnsureSuccessStatusCode();

        // Observe the public change event via ABP's local transport. Drain older events
        // before each mutation so an earlier membership change cannot satisfy the assertion.
        async Task<long> UserVersionAsync()
        {
            var events = new List<PermissionChanged>();
            await ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
            {
                using var subscription = services.GetRequiredService<IDistributedEventBus>()
                    .Subscribe<PermissionChanged>(change =>
                    {
                        events.Add(change);
                        return Task.CompletedTask;
                    });
                await services.GetRequiredService<PermissionChangeOutbox>().PublishPendingAsync(default);
            }, fixture.Settings);
            return Assert.Single(events, e => e.Kind == "UserAuthorizationChanged" &&
                e.ObjectId == user.ToString()).Version;
        }

        await AssignAsync(0, first, both);
        var memberVersion = await UserVersionAsync();
        (await manager.PostAsJsonAsync("/api/iam/roles", new
        {
            name = "主管", permissions = new[] { "IAM.Users", "IAM.Audit" }
        })).EnsureSuccessStatusCode();
        var roles = await manager.GetFromJsonAsync<JsonElement[]>("/api/iam/roles");
        Guid Role(string name) => roles!.Single(row => row.GetProperty("name").GetString() == name)
            .GetProperty("id").GetGuid();
        Task<HttpResponseMessage> GrantAsync(Guid organizationId, string role, int version = 1) =>
            manager.PostAsJsonAsync(path, new { organizationId, roleId = Role(role), version, reason = "工厂任职" });
        async Task<Guid?[]> EffectiveAsync(string feature, Guid? selected = null)
        {
            var url = selected == null ? scopes : $"{scopes}?organizationId={selected}";
            var result = await employee.GetFromJsonAsync<JsonElement>(url);
            return result.GetProperty("permissions").TryGetProperty(feature, out var ids)
                ? ids.Deserialize<Guid?[]>()! : [];
        }

        Assert.Equal(HttpStatusCode.Conflict, (await GrantAsync(first, "系统管理员")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await GrantAsync(Guid.NewGuid(), "主管")).StatusCode);
        (await GrantAsync(first, "主管")).EnsureSuccessStatusCode();
        Assert.True(await UserVersionAsync() > memberVersion);
        Assert.Equal(HttpStatusCode.Conflict, (await GrantAsync(first, "主管")).StatusCode);
        Assert.Equal([first], await EffectiveAsync("IAM.Users"));
        Assert.Empty(await EffectiveAsync("IAM.Users", second));
        Assert.Equal(HttpStatusCode.Conflict, (await employee.GetAsync($"{scopes}?organizationId={Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await employee.GetAsync("/api/iam/users")).StatusCode);
        (await GrantAsync(second, "主管")).EnsureSuccessStatusCode();
        Assert.Equal([first, second], (await EffectiveAsync("IAM.Users")).Order());
        await AssignAsync(1, second, both);
        Assert.Equal([first], await EffectiveAsync("IAM.Users", first));
        var grants = (await manager.GetFromJsonAsync<JsonElement>(path)).GetProperty("items").EnumerateArray().ToArray();
        var id = Assert.Single(grants!, g => g.GetProperty("organizationId").GetGuid() == first).GetProperty("id").GetGuid();
        var priorVersion = await UserVersionAsync();
        (await manager.DeleteAsync($"{path}/{id}")).EnsureSuccessStatusCode();
        Assert.True(await UserVersionAsync() > priorVersion);
        Assert.Equal([second], await EffectiveAsync("IAM.Users"));
        await AssignAsync(2, first, [first]);
        await AssignAsync(3, first, both);
        Assert.Empty(await EffectiveAsync("IAM.Users"));
        Assert.Empty((await manager.GetFromJsonAsync<JsonElement>(path)).GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal([null], await EffectiveAsync("IAM.Access"));
    }
}
