using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProjectMembershipTests
{
    private const string List = "Browse/IAM.Product.List/Product/Read/List";

    public ProjectMembershipTests()
    {
    }

    [Fact]
    public async Task Search_and_save_enforce_the_current_delegation_and_recheck_existing_references()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var admin = shop.Admin;
        var path = shop.Features("主管");
        var endpoint = path + "/options";
        var query = new { scope = List, field = "projectId", search = "生产", limit = 1 };
        var page = await admin.PostAsJsonAsync(endpoint, query);
        page.EnsureSuccessStatusCode();
        var initial = await page.Content.ReadFromJsonAsync<JsonElement>();
        var project = Assert.Single(initial.GetProperty("items").EnumerateArray());
        Assert.Equal("生产一", project.GetProperty("name").GetString());
        var first = project.GetProperty("code").GetGuid();
        var cursor = initial.GetProperty("nextCursor").GetString();
        var next = await admin.PostAsJsonAsync(endpoint, new { query.scope, query.field, query.search, query.limit, cursor });
        var outside = (await next.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("code").GetGuid();
        Assert.NotEqual(first, outside);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(endpoint,
            new { query.scope, query.field, query.limit, provider = "https://example.org" })).StatusCode);

        static object Option(string field, Guid value) => new { type = "comparison", field, @operator = "eq", value };
        async Task<HttpResponseMessage> SaveAsync(HttpClient client, int version, params object[] children)
        {
            var revision = (await client.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
            return await client.PutAsJsonAsync(path, new
            {
                revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [List] = "policy:生产" },
                policy = new { name = "生产", version, condition = new { type = "and", children } }
            });
        }
        var allowed = Option("projectId", first);
        (await SaveAsync(admin, 0, allowed)).EnsureSuccessStatusCode();
        var policy = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/delegations/policies")).GetProperty("items")[0].GetProperty("id").GetGuid();
        var role = Guid.Parse(path.Split('/')[4]);
        var password = "A!" + Guid.NewGuid();
        (await admin.PostAsJsonAsync("/api/iam/users", new { userName = "planner", name = "计划员", password })).EnsureSuccessStatusCode();
        var actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=planner"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync("/api/iam/roles",
            new { name = "计划", permissions = new[] { "IAM.Access", "IAM.Roles" } })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/iam/users/{actor}/roles", new { roles = new[] { "计划" } })).EnsureSuccessStatusCode();
        var delegation = new SetDelegationInput([], [shop.First], [role], [], ["IAM"], [policy], null, null, 0);
        (await admin.PutAsJsonAsync($"/api/iam/delegations/{actor}", delegation)).EnsureSuccessStatusCode();
        using var manager = await shop.LoginAsync("planner", password);
        var scoped = await manager.PostAsJsonAsync(endpoint, query with { limit = 20 });
        var only = Assert.Single((await scoped.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items").EnumerateArray());
        Assert.Equal(first, only.GetProperty("code").GetGuid());
        var factories = await manager.PostAsJsonAsync(endpoint, query with { field = "organizationId", search = "" });
        Assert.Equal(shop.First, (await factories.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("items")[0].GetProperty("code").GetGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PostAsJsonAsync(shop.Features("员工") + "/options", query)).StatusCode);
        foreach (var invalid in new[] { Option("projectId", outside), Option("projectId", Guid.NewGuid()),
                     Option("organizationId", first), Option("organizationId", shop.Second) })
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(manager, 1, invalid)).StatusCode);
        (await SaveAsync(manager, 1, allowed, Option("organizationId", shop.First))).EnsureSuccessStatusCode();
        Assert.Equal(["A"], await ItemsAsync(shop.Gateway));
        shop.DisableProject(first);
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync("/api/iam/products")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(manager, 2, allowed)).StatusCode);
        var saved = await manager.GetFromJsonAsync<JsonElement>(path);
        var condition = saved.GetProperty("policies")[0].GetProperty("condition");
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(new
        {
            type = "and", children = new[] { allowed, Option("organizationId", shop.First) }
        }), condition));
        var replay = await manager.PutAsJsonAsync(path, new
        {
            revision = saved.GetProperty("revision").GetString(), features = new[] { "Browse" },
            scopes = new Dictionary<string, string> { [List] = "policy:生产" }
        });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);
    }

    [Fact]
    public async Task Current_membership_changes_rows_and_fields_immediately_and_an_unavailable_source_stops_the_request()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var path = shop.Features("主管");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        const string cards = "Browse/IAM.Product.Cards/Product/Read/List";
        const string download = "Export/IAM.Product.Export/Product/Export/Download";
        const string detail = "Browse/IAM.Product.Card/Product/Read/Detail";
        const string scope = "policy:参与";
        var member = new { type = "relation", name = "projectMember" };
        var personal = new { type = "comparison", field = "owner", @operator = "eq", binding = "currentUser" };
        var condition = new { type = "or", children = new object[] { member, personal } };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse", "Export" }, policy = new { name = "参与", version = 0, condition },
            scopes = new Dictionary<string, string> { [List] = scope, [cards] = scope, [detail] = scope, [download] = scope },
            exports = new[] { download + "/costAmount" },
            reads = new Dictionary<string, string>
            {
                [cards + "/costAmount"] = "plain", [detail + "/costAmount"] = "plain",
                [download + "/costAmount"] = "plain"
            }
        })).EnsureSuccessStatusCode();
        var client = shop.Gateway;
        Assert.Equal(["D"], await ItemsAsync(client));
        await shop.ChangeProjectsAsync("生产一", additional: 2000);
        Assert.Equal(["A", "D"], await ItemsAsync(client));
        const string export = "/api/iam/products/export?field=name&field=costAmount";
        var file = await client.GetFromJsonAsync<JsonElement>(export);
        Assert.Equal(3000m, file.GetProperty("items")[0].GetProperty("costAmount").GetDecimal());
        const string url = "/api/iam/products/cards";
        var page = await client.GetFromJsonAsync<JsonElement>(url);
        Assert.Equal(3000m, page.GetProperty("items")[0].GetProperty("costAmount").GetDecimal());
        for (var i = 0; i < 2; i++)
            Assert.Equal(3000m, (await client.GetFromJsonAsync<JsonElement>(url + "/A")).GetProperty("costAmount").GetDecimal());
        Assert.True(shop.CardCacheHits > 0);
        await shop.ChangeProjectsAsync("生产二");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(url + "/A")).StatusCode);
        Assert.Equal(["D", "F"], await ItemsAsync(client));
        Assert.Equal(["D", "F"], (await client.GetFromJsonAsync<JsonElement>(url)).GetProperty("items")
            .EnumerateArray().Select(i => i.GetProperty("name").GetString()));
        await shop.ChangeProjectsAsync(null);
        Assert.Equal(["D"], await ItemsAsync(client));
        var updated = await client.GetFromJsonAsync<JsonElement>(export);
        Assert.Equal("D", Assert.Single(updated.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
        shop.StopMembershipProvider();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(export)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/iam/products")).StatusCode);
    }

    private static async Task<string[]> ItemsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/iam/products")).GetProperty("items").Deserialize<string[]>()!;
}
