using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductQueryTests
{
    public ProductQueryTests()
    {
    }

    private const string Products = "/api/iam/products";
    private const string ListUse = "Browse/IAM.Product.List/Product/Read/List";

    [Fact]
    public async Task One_list_limits_each_assignment_before_count_sum_order_and_page()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        using var client = shop.Gateway;
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Products)).StatusCode);
        await shop.GrantAsync("主管", new() { [ListUse] = "organization" }, "Browse");
        await shop.GrantAsync("员工", new() { [ListUse] = "self" }, "Browse");
        client.DefaultRequestHeaders.Add("__tenant", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Tenant-Id", Guid.NewGuid().ToString());
        client.DefaultRequestHeaders.Add("X-Nexus-Organization", shop.Second.ToString());
        var page = await client.GetFromJsonAsync<JsonElement>(Products + "?skip=1&take=2");
        Assert.Equal(3, page.GetProperty("total").GetInt32());
        Assert.Equal(13, page.GetProperty("sum").GetInt32());
        Assert.Equal(["C", "D"], page.GetProperty("items").Deserialize<string[]>()!);
        var selected = await client.GetFromJsonAsync<JsonElement>(Products + "?organizationId=" + shop.Second);
        Assert.Equal(["C"], selected.GetProperty("items").Deserialize<string[]>()!);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Products + "?organizationId=" + Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task Detail_edit_and_export_use_separate_scopes_without_leaking_hidden_products()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        const string detail = "Browse/IAM.Product.Detail/Product/Read/Detail";
        const string edit = "Browse/IAM.Product.Edit/Product/Edit/Load";
        const string visible = "Browse/IAM.Product.Edit/Product/Read/Visibility";
        const string export = "Export/IAM.Product.Export/Product/Export/Download";
        await shop.GrantAsync("主管", new()
        {
            [detail] = "organization", [edit] = "self", [visible] = "organization"
        }, "Browse");
        await shop.GrantAsync("员工", new()
        {
            [detail] = "self", [visible] = "self", [export] = "self"
        }, "Browse", "Export");
        foreach (var name in new[] { "A", "C", "D" })
            Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Products + "/detail/" + name)).StatusCode);
        foreach (var name in new[] { "B", "missing" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Products + "/detail/" + name)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Products + "/edit/" + name)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Products + "/edit/A?purpose=Detail")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Products + "/edit/C")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Products + "/edit/D")).StatusCode);
        var result = await client.GetFromJsonAsync<JsonElement>(Products + "/export");
        Assert.Equal("C", Assert.Single(result.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task Combined_contributions_and_hot_replicas_follow_changes_without_notifications()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        using var replica = await shop.ReplicaAsync();
        const string route = Products + "/combined";
        const string browse = "Browse/IAM.Product.Combined/Product/Read/List";
        const string check = "Inspect/IAM.Product.Combined/Product/Read/List";
        static async Task<string[]> ItemsAsync(HttpClient client) =>
            (await client.GetFromJsonAsync<JsonElement>(route)).GetProperty("items").Deserialize<string[]>()!;

        await shop.GrantAsync("主管", new() { [browse] = "organization" }, "Browse", "Gate");
        await shop.GrantAsync("员工", new() { [browse] = "organization", [check] = "organization" },
            "Browse", "Inspect", "Gate");
        Assert.Equal(["B", "C"], await ItemsAsync(shop.Gateway));
        Assert.Equal(["B", "C"], await ItemsAsync(replica));

        await shop.UseAnyFeatureAsync();
        Assert.Equal(["A", "B", "C", "D"], await ItemsAsync(shop.Gateway));
        Assert.Equal(["A", "B", "C", "D"], await ItemsAsync(replica));
        await shop.GrantAsync("主管", new() { [browse] = "self" }, "Browse", "Gate");
        Assert.Equal(["B", "C", "D"], await ItemsAsync(replica));
        await shop.GrantAsync("主管", new() { [browse] = "subtree" }, "Browse", "Gate");
        Assert.Equal(["A", "B", "C", "D", "F"], await ItemsAsync(shop.Gateway));
        await shop.GrantAsync("主管", new() { [browse] = "all" }, "Browse", "Gate");
        await shop.GrantAsync("员工", new(), "Gate");
        Assert.Equal(["A", "D", "F"], await ItemsAsync(replica));
        await shop.GrantAsync("主管", new(), "Gate");
        Assert.Empty(await ItemsAsync(shop.Gateway));
    }
}
