using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class DelegatedAdminTests
{
    private const string Users = "/api/iam/users";
    private const string Organizations = "/api/iam/organizations";
    private const string Roles = "/api/iam/roles";

    public DelegatedAdminTests()
    {
    }

    [Fact]
    public async Task Platform_limits_a_manager_to_selected_staff_before_paging()
    {
        await using var fixture = new AdminFixture();
        var now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        var clock = new FakeTimeProvider(now);
        await fixture.StartAsync(configureApi: services => services.AddSingleton<TimeProvider>(clock));
        await fixture.GrantAsync("IAM.Applications", "IAM.Users", "IAM.Organizations", "IAM.Roles");
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var manager = (await fixture.LoginAsync()).Api;
        async Task<Guid> FindAsync(string name) =>
            (await admin.GetFromJsonAsync<JsonElement>($"{Users}?userName={name}"))
                .GetProperty("items")[0].GetProperty("id").GetGuid();
        var reader = await FindAsync("reader");
        var password = "A!" + Guid.NewGuid();
        foreach (var userName in new[] { "worker", "external" })
            (await admin.PostAsJsonAsync(Users, new { userName, name = userName, password })).EnsureSuccessStatusCode();
        var worker = await FindAsync("worker");
        var path = $"/api/iam/delegations/{reader}";
        var input = new SetDelegationInput([worker], [], [], [], [], [], null, null, 0);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.PutAsJsonAsync(path, input)).StatusCode);
        var saved = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(1, saved.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(path, input)).StatusCode);
        var page = await manager.GetFromJsonAsync<JsonElement>(Users + "?pageSize=1");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(worker, page.GetProperty("items")[0].GetProperty("id").GetGuid());

        var outside = await FindAsync("external");
        foreach (var name in new[] { "一厂", "二厂" })
            (await admin.PostAsJsonAsync(Organizations, new { name, kind = "工厂" })).EnsureSuccessStatusCode();
        var orgs = (await admin.GetFromJsonAsync<JsonElement>(Organizations)).GetProperty("items").EnumerateArray().ToArray();
        var first = orgs[0].GetProperty("id").GetGuid();
        var second = orgs[1].GetProperty("id").GetGuid();
        string Member(Guid user) => $"{Organizations}/members/{user}";
        foreach (var user in new[] { worker, outside })
            (await admin.PutAsJsonAsync(Member(user), new { organizationIds = new[] { first, second },
                primaryId = first, version = 0 })).EnsureSuccessStatusCode();
        foreach (var name in new[] { "业务", "维护", "高管" })
            (await admin.PostAsJsonAsync(Roles, new { name, permissions = Array.Empty<string>() })).EnsureSuccessStatusCode();
        var roles = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!;
        Guid Role(string name) => roles.Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        var business = Role("业务");
        var end = now.AddHours(1);
        var scope = new SetDelegationInput([worker], [first], [Role("维护")], [business], ["File"], [], now, end, 1);
        (await admin.PutAsJsonAsync(path, scope)).EnsureSuccessStatusCode();
        var visible = Assert.Single((await manager.GetFromJsonAsync<JsonElement>(Organizations)).GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal(first, visible.GetProperty("id").GetGuid());
        Assert.Equal("维护", Assert.Single((await manager.GetFromJsonAsync<JsonElement[]>(Roles))!).GetProperty("name").GetString());
        Assert.Equal("业务", Assert.Single((await manager.GetFromJsonAsync<JsonElement>(Roles + "/assignable")).GetProperty("items").EnumerateArray().ToArray())
            .GetProperty("name").GetString());
        Assert.Equal("File", Assert.Single((await manager.GetFromJsonAsync<JsonElement[]>("/api/iam/applications"))!)
            .GetProperty("code").GetString());
        var member = await manager.GetFromJsonAsync<JsonElement>(Member(worker));
        Assert.Equal([first], member.GetProperty("organizationIds").Deserialize<Guid[]>()!);
        async Task DeniedAsync(Task<HttpResponseMessage> call) =>
            Assert.Equal(HttpStatusCode.Forbidden, (await call).StatusCode);
        await DeniedAsync(manager.GetAsync(Member(outside)));
        await DeniedAsync(manager.PutAsJsonAsync($"{Users}/{outside}/active", new { isActive = false }));
        await DeniedAsync(manager.PutAsJsonAsync($"{Users}/{worker}/roles", new { roles = new[] { "业务" } }));
        await DeniedAsync(manager.PutAsJsonAsync($"{Users}/{reader}/roles", new { roles = new[] { "系统管理员" } }));
        await DeniedAsync(manager.PutAsJsonAsync(Member(worker), new { organizationIds = new[] { first },
            primaryId = first, version = 1 }));
        await DeniedAsync(manager.DeleteAsync($"{Roles}/{business}"));
        await DeniedAsync(manager.GetAsync($"{Roles}/{Role("维护")}/features/IAM"));
        await DeniedAsync(manager.PutAsJsonAsync($"{Roles}/{Role("维护")}", new { permissions = new[] { "IAM.Users" } }));
        Task<HttpResponseMessage> Grant(Guid id, Guid org, Guid role, DateTimeOffset? start, DateTimeOffset? until) =>
            manager.PostAsJsonAsync(Member(id) + "/roles", new GrantScopedRoleInput(org, role, "代理", 1, start, until));
        await DeniedAsync(Grant(worker, second, business, now, end));
        await DeniedAsync(Grant(outside, first, business, now, end));
        await DeniedAsync(Grant(worker, first, Role("维护"), now, end));
        await DeniedAsync(Grant(worker, first, Role("高管"), now, end));
        await DeniedAsync(Grant(worker, first, business, null, null));
        await DeniedAsync(Grant(worker, first, business, now.AddMinutes(-1), end));
        await DeniedAsync(Grant(worker, first, business, now, end.AddMinutes(1)));
        await DeniedAsync(Grant(reader, first, business, now, end));
        (await Grant(worker, first, business, now, end)).EnsureSuccessStatusCode();
        var history = Member(worker) + "/roles/history";
        Assert.Equal(1, (await admin.GetFromJsonAsync<JsonElement>(history)).GetProperty("total").GetInt32());
        (await admin.PostAsJsonAsync(Member(worker) + "/roles", new GrantScopedRoleInput(second, business,
            "二厂", 1))).EnsureSuccessStatusCode();
        var otherId = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(Member(worker) + "/roles")).GetProperty("items").EnumerateArray().ToArray(),
            a => a.GetProperty("organizationId").GetGuid() == second).GetProperty("id").GetGuid();
        await DeniedAsync(manager.DeleteAsync($"{Member(worker)}/roles/{otherId}"));
        Assert.Equal(1, (await manager.GetFromJsonAsync<JsonElement>(history)).GetProperty("total").GetInt32());
        var audit = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!;
        Assert.Contains(audit, row => row.GetProperty("action").GetString() == "DelegationDenied");
        clock.SetUtcNow(end);
        await DeniedAsync(manager.GetAsync(Users));
    }

    [Fact]
    public async Task Granting_business_access_does_not_give_the_delegate_product_data()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var admin = shop.Admin;
        async Task<Guid> IdAsync(string name) =>
            (await admin.GetFromJsonAsync<JsonElement>($"{Users}?userName={name}")).GetProperty("items")[0]
                .GetProperty("id").GetGuid();
        var reader = await IdAsync("reader");
        var password = "Ab1!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync(Users, new { userName = "manager", name = "管理员", password })).EnsureSuccessStatusCode();
        var manager = await IdAsync("manager");
        (await admin.PostAsJsonAsync(Roles, new { name = "分厂管理", permissions = new[]
            { "IAM.Access", "IAM.Users", "IAM.Roles", "IAM.Organizations" } })).EnsureSuccessStatusCode();
        var memberRoles = $"{Users}/{manager}/roles";
        (await admin.PutAsJsonAsync(memberRoles, new { roles = new[] { "分厂管理" } })).EnsureSuccessStatusCode();
        using var actor = await shop.LoginAsync("manager", password);
        var elevated = new { roles = new[] { "分厂管理", "系统管理员" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await actor.PutAsJsonAsync(memberRoles, elevated)).StatusCode);
        const string productUse = "Browse/IAM.Product.List/Product/Read/List";
        var path = shop.Features("主管");
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        (await admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [productUse] = "policy:工厂" },
            policy = new { name = "工厂", version = 0, condition = new
                { type = "and", children = new[] { new
                    { type = "comparison", field = "organization", @operator = "eq", binding = "assignment" } } } }
        })).EnsureSuccessStatusCode();
        var policy = Assert.Single(((await admin.GetFromJsonAsync<JsonElement>("/api/iam/delegations/policies")).GetProperty("items").Deserialize<DelegationPolicyDto[]>(JsonSerializerOptions.Web))!);
        var roles = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!;
        Guid Role(string name) => roles.Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        var grants = $"{Organizations}/members/{reader}/roles";
        var active = (await admin.GetFromJsonAsync<JsonElement>(grants)).GetProperty("items").EnumerateArray().ToArray();
        var source = active.Single(r => r.GetProperty("roleId").GetGuid() == Role("主管"));
        (await admin.DeleteAsync($"{grants}/{source.GetProperty("id").GetGuid()}")).EnsureSuccessStatusCode();
        const string products = "/api/iam/products";
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(products)).StatusCode);
        var boundary = $"/api/iam/delegations/{manager}";
        var config = new SetDelegationInput([reader], [shop.First], [Role("员工")], [Role("主管")], ["IAM"], [], null, null, 0);
        (await admin.PutAsJsonAsync(boundary, config)).EnsureSuccessStatusCode();
        var features = shop.Features("员工");
        var state = await actor.GetFromJsonAsync<JsonElement>(features);
        Assert.Empty(state.GetProperty("policies").EnumerateArray());
        var attempt = new { revision = state.GetProperty("revision").GetString(), features = new[] { "Browse" },
            scopes = new Dictionary<string, string> { [productUse] = "policy:工厂" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await actor.PutAsJsonAsync(features, attempt)).StatusCode);
        (await actor.PostAsJsonAsync(grants, new GrantScopedRoleInput(shop.First, Role("主管"), "一厂代授", 1)))
            .EnsureSuccessStatusCode();
        var items = (await shop.Gateway.GetFromJsonAsync<JsonElement>(products)).GetProperty("items");
        Assert.Equal(["A", "D"], items.Deserialize<string[]>()!);
        Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(products)).StatusCode);
        (await admin.PutAsJsonAsync(boundary, new SetDelegationInput([reader], [shop.First], [Role("员工")],
            [], ["IAM"], [policy.Id], null, null, 1))).EnsureSuccessStatusCode();
        (await actor.PutAsJsonAsync(features, attempt)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await actor.GetAsync(products)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await actor.PostAsJsonAsync(grants,
            new GrantScopedRoleInput(shop.First, Role("主管"), "再次申请", 1))).StatusCode);
    }

    [Fact]
    public async Task Concurrent_expiry_disablement_and_removal_preserve_permanent_platform_access()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var replica = await fixture.ReplicaAsync(admin);
        async Task<Guid> FindAsync(string name) =>
            (await admin.GetFromJsonAsync<JsonElement>($"{Users}?userName={name}")).GetProperty("items")[0]
                .GetProperty("id").GetGuid();
        var reader = await FindAsync("reader");
        var original = await FindAsync("admin");
        (await admin.PostAsJsonAsync(Organizations, new { name = "总部", kind = "公司" })).EnsureSuccessStatusCode();
        var org = (await admin.GetFromJsonAsync<JsonElement>(Organizations)).GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync(Roles, new { name = "值班管理", permissions = new[] { "IAM.Roles", "IAM.Users" } }))
            .EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(r => r.GetProperty("name").GetString() == "值班管理").GetProperty("id").GetGuid();
        const string positions = Organizations + "/positions";
        (await admin.PostAsJsonAsync(positions, new { name = "值班", organizationId = org, roleIds = new[] { role } }))
            .EnsureSuccessStatusCode();
        var post = (await admin.GetFromJsonAsync<JsonElement>(positions)).GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"{Organizations}/members/{reader}";
        (await admin.PutAsJsonAsync(member + "/transfer", new
        {
            membership = new { organizationIds = new[] { org }, primaryId = org, version = 0 },
            positionIds = new[] { post }
        })).EnsureSuccessStatusCode();
        var start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()).AddHours(-1);
        var end = start.AddHours(3);
        (await admin.PostAsJsonAsync(member + "/roles", new GrantScopedRoleInput(org, role, "代理", 1, start, end)))
            .EnsureSuccessStatusCode();
        var limited = new SetDelegationInput([], [org], [], [], [], [], start, end, 0);
        (await admin.PutAsJsonAsync($"/api/iam/delegations/{reader}", limited)).EnsureSuccessStatusCode();
        var remove = new { roles = Array.Empty<string>() };
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"{Users}/{original}/roles", remove)).StatusCode);
        var promote = new { roles = new[] { "系统管理员" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync($"{Users}/{reader}/roles", promote)).StatusCode);

        var password = "Ab1!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync(Users, new { userName = "backup", name = "备用", password })).EnsureSuccessStatusCode();
        var backup = await FindAsync("backup");
        (await admin.PutAsJsonAsync($"{Users}/{backup}/roles", promote)).EnsureSuccessStatusCode();
        var disabled = admin.PutAsJsonAsync($"{Users}/{backup}/active", new { isActive = false });
        var shorten = replica.PutAsJsonAsync($"/api/iam/delegations/{backup}", limited);
        var revoke = replica.PutAsJsonAsync($"{Users}/{original}/roles", remove);
        await Task.WhenAll(disabled, shorten, revoke);
        Assert.Equal(HttpStatusCode.Forbidden, (await shorten).StatusCode);
        Assert.Equal([204, 409], new[] { (int)(await disabled).StatusCode, (int)(await revoke).StatusCode }.Order());
        using var survivor = (await disabled).IsSuccessStatusCode
            ? await fixture.ReplicaAsync(admin)
            : (await fixture.LoginAsync("backup", password)).Api;
        Assert.Equal(HttpStatusCode.OK, (await survivor.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await survivor.GetAsync(Roles)).StatusCode);
    }
}
