using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductPolicyTests
{
    private const string ListUse = "Browse/IAM.Product.List/Product/Read/List";
    private const string Name = "工厂规则";
    private const string Scope = "policy:" + Name;
    private static readonly object Personal = new { type = "comparison", field = "owner", @operator = "eq", binding = "currentUser" };
    private static readonly object Assignment = new { type = "comparison", field = "organization", @operator = "eq", binding = "assignment" };

    public ProductPolicyTests()
    {
    }

    private static async Task<HttpResponseMessage> SaveAsync(ProductFixture shop, object condition, int version = 0)
    {
        var path = shop.Features("主管");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        return await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [ListUse] = Scope },
            policy = new { name = Name, version, condition }
        });
    }

    private static async Task<string[]> ItemsAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>("/api/iam/products")).GetProperty("items").Deserialize<string[]>()!;

    [Fact]
    public async Task Role_editor_can_share_a_validated_group_with_a_second_role()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        foreach (var children in new object[][]
        {
            [],
            [Personal, new { type = "comparison", field = "owner", @operator = "eq", binding = "assignment" }],
            [Personal, new { type = "comparison", field = "organization", @operator = "eq", binding = "unknown" }],
            [new { type = "comparison", field = "businessDate", @operator = "le", value = 20261225 }],
            [new { type = "comparison", field = "owner", @operator = "eq", binding = "currentUser", sql = "true" }]
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(shop, new { type = "or", children })).StatusCode);
        var rule = new { type = "and", children = new object[] { Assignment, new { type = "or", children = new[]
        {
            Personal, new { type = "comparison", field = "organization", @operator = "eq", binding = "primary" }
        } } } };
        (await SaveAsync(shop, rule)).EnsureSuccessStatusCode();
        var state = await shop.Admin.GetFromJsonAsync<JsonElement>(shop.Features("员工"));
        var policy = Assert.Single(state.GetProperty("policies").EnumerateArray());
        Assert.Equal(Name, policy.GetProperty("name").GetString());
        Assert.Equal(1, policy.GetProperty("version").GetInt32());
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(rule), policy.GetProperty("condition")));
        await shop.GrantAsync("员工", new() { [ListUse] = Scope }, "Browse");
        Assert.Equal(["A", "C", "D"], await ItemsAsync(shop.Gateway));

        // A shared condition must not share the permissions attached to each matching role.
        const string cards = "Browse/IAM.Product.Cards/Product/Read/List";
        var path = shop.Features("主管");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [cards] = Scope },
            reads = new Dictionary<string, string> { [cards + "/costAmount"] = "plain" }
        })).EnsureSuccessStatusCode();
        await shop.GrantAsync("员工", new() { [cards] = Scope }, "Browse");
        var items = (await shop.Gateway.GetFromJsonAsync<JsonElement>("/api/iam/products/cards")).GetProperty("items");
        Assert.Equal(["A", "C", "D"], items.EnumerateArray().Select(i => i.GetProperty("name").GetString()));
        Assert.Equal(3000m, items[0].GetProperty("costAmount").GetDecimal());
        Assert.False(items[1].TryGetProperty("costAmount", out _));
    }

    [Fact]
    public async Task Shared_changes_reach_both_roles_on_the_next_replica_request_while_unlinked_roles_stay_current()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        using var replica = await shop.ReplicaAsync();
        var initial = new { type = "or", children = new[] { Assignment, Personal } };
        (await SaveAsync(shop, initial)).EnsureSuccessStatusCode();
        await shop.GrantAsync("员工", new() { [ListUse] = Scope }, "Browse");
        const string export = "Export/IAM.Product.Export/Product/Export/Download";
        await shop.GrantAsync("Reader", new() { [export] = "self" }, "Export");
        async Task<string?> RevisionAsync(string role) =>
            (await shop.Admin.GetFromJsonAsync<JsonElement>(shop.Features(role))).GetProperty("revision").GetString();
        var independent = await RevisionAsync("Reader");
        var linked = await RevisionAsync("员工");
        Assert.Equal(["A", "B", "C", "D"], await ItemsAsync(replica));
        var narrowed = new { type = "and", children = new[] { Assignment, Personal } };
        (await SaveAsync(shop, narrowed, 1)).EnsureSuccessStatusCode();
        Assert.Equal(["C", "D"], await ItemsAsync(replica));
        var result = await replica.GetFromJsonAsync<JsonElement>("/api/iam/products/export");
        Assert.Equal(["C", "D"], result.GetProperty("items").EnumerateArray().Select(p => p.GetProperty("name").GetString()));
        Assert.Equal(HttpStatusCode.Conflict, (await SaveAsync(shop, initial, 1)).StatusCode);
        Assert.NotEqual(linked, await RevisionAsync("员工"));
        Assert.Equal(independent, await RevisionAsync("Reader"));
    }
}
