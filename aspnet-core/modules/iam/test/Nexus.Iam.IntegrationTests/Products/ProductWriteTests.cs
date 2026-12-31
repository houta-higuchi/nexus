using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductWriteTests
{
    private const string Products = "/api/iam/products";
    private const string List = "Browse/IAM.Product.List/Product/Read/List";
    private const string Create = "Create/IAM.Product.Create/Product/Create/Target";

    private const string Edit = "Update/IAM.Product.Update/Product/Edit/Save";
    private const string Visible = "Update/IAM.Product.Update/Product/Read/Visibility";
    private const string Source = "Transfer/IAM.Product.Transfer/Product/Transfer/Source";
    private const string Destination = "Transfer/IAM.Product.Transfer/Product/Transfer/Target";
    private const string Delete = "Delete/IAM.Product.Delete/Product/Delete/Original";

    public ProductWriteTests()
    {
    }

    [Fact]
    public async Task Create_uses_the_primary_or_selected_organization_and_the_real_actor()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        foreach (var role in new[] { "主管", "员工" })
            await shop.GrantAsync(role, new() { [List] = "self", [Create] = "self" }, "Browse", "Create");

        var selected = "?organizationId=" + shop.Second;
        (await client.PostAsJsonAsync(Products, new { name = "G", quantity = 3 })).EnsureSuccessStatusCode();
        (await client.PostAsJsonAsync(Products + selected, new { name = "H", quantity = 5 })).EnsureSuccessStatusCode();
        foreach (var input in new object[]
        {
            new { name = "I", quantity = 1, organizationId = shop.Second },
            new { name = "J", quantity = 2, creatorId = Guid.NewGuid() },
            new { name = "K", quantity = 4, ownerId = Guid.NewGuid() }
        })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Products, input)).StatusCode);

        var mine = await client.GetFromJsonAsync<JsonElement>(Products + selected);
        Assert.Equal(["C", "H"], mine.GetProperty("items").Deserialize<string[]>()!);
        var all = await client.GetFromJsonAsync<JsonElement>(Products);
        Assert.Equal(["C", "D", "G", "H"], all.GetProperty("items").Deserialize<string[]>()!);
        await shop.GrantAsync("Reader", new() { [List] = "all" }, "Browse");
        all = await client.GetFromJsonAsync<JsonElement>(Products);
        Assert.Equal(["A", "B", "C", "D", "F", "G", "H"], all.GetProperty("items").Deserialize<string[]>()!);

        await shop.GrantAsync("Reader", new() { [List] = "all", [Create] = "all" }, "Browse", "Create");
        await shop.RemoveMembershipsAsync();
        Assert.Equal(HttpStatusCode.Forbidden,
            (await client.PostAsJsonAsync(Products, new { name = "L", quantity = 7 })).StatusCode);
        all = await client.GetFromJsonAsync<JsonElement>(Products);
        Assert.DoesNotContain("L", all.GetProperty("items").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task Existing_products_require_the_original_row_and_each_destination_independently()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        await shop.GrantAsync("主管", new()
        {
            [List] = "organization", [Visible] = "organization", [Edit] = "self", [Delete] = "self",
            ["Delete/IAM.Product.Delete/Product/Read/Visibility"] = "organization"
        }, "Browse", "Update", "Delete");
        await shop.GrantAsync("员工", new() { [List] = "organization" }, "Browse");

        Task<HttpResponseMessage> EditAsync(string name, object input) =>
            client.PutAsJsonAsync(Products + "/" + name, input);
        Task<HttpResponseMessage> TransferAsync(string name, Guid id) =>
            client.PostAsJsonAsync(Products + "/" + name + "/transfer", new { organizationId = id });
        async Task<int> SumAsync(Guid id) =>
            (await client.GetFromJsonAsync<JsonElement>(Products + "?organizationId=" + id)).GetProperty("sum").GetInt32();

        foreach (var name in new[] { "missing", "B", "E" })
            Assert.Equal(HttpStatusCode.NotFound, (await EditAsync(name, new { quantity = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await EditAsync("A", new { quantity = 9 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await EditAsync("D", new { quantity = 7, organizationId = shop.Second })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await EditAsync("D", new { quantity = 7, ownerId = Guid.NewGuid() })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await TransferAsync("D", shop.Second)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync(Products + "/A")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(Products + "/B")).StatusCode);
        Assert.Equal(9, await SumAsync(shop.First));
        Assert.Equal(6, await SumAsync(shop.Second));
        (await EditAsync("D", new { quantity = 10 })).EnsureSuccessStatusCode();

        await shop.GrantAsync("主管", new()
        {
            [List] = "organization", [Source] = "organization", [Destination] = "organization"
        }, "Browse", "Transfer");
        Assert.Equal(HttpStatusCode.Forbidden, (await TransferAsync("D", shop.Second)).StatusCode);
        Assert.Equal(11, await SumAsync(shop.First));
        await shop.GrantAsync("员工", new()
        {
            [List] = "organization", [Destination] = "organization", [Delete] = "self",
            ["Transfer/IAM.Product.Transfer/Product/Read/Visibility"] = "organization"
        }, "Browse", "Transfer", "Delete");
        Assert.Equal(HttpStatusCode.Forbidden, (await TransferAsync("C", shop.First)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Products + "/D/transfer",
            new { organizationId = shop.Second, quantity = 20 })).StatusCode);
        (await TransferAsync("D", shop.Second)).EnsureSuccessStatusCode();
        Assert.Equal(1, await SumAsync(shop.First));
        Assert.Equal(16, await SumAsync(shop.Second));
        (await client.DeleteAsync(Products + "/D")).EnsureSuccessStatusCode();
        Assert.Equal(6, await SumAsync(shop.Second));
    }

    [Fact]
    public async Task A_transfer_between_load_and_save_stops_the_stale_write()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        await shop.GrantAsync("主管", new()
        {
            [Edit] = "organization", [Source] = "organization", [Delete] = "organization"
        }, "Update", "Transfer", "Delete");
        await shop.GrantAsync("员工", new()
        {
            [List] = "organization", [Destination] = "organization"
        }, "Browse", "Transfer");

        async Task MoveAsync(string name) =>
            (await client.PostAsJsonAsync(Products + "/" + name + "/transfer",
                new { organizationId = shop.Second })).EnsureSuccessStatusCode();

        shop.BeforeNextSave(() => MoveAsync("D"));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync(Products + "/D", new { quantity = 100 })).StatusCode);
        shop.BeforeNextSave(() => MoveAsync("A"));
        Assert.Equal(HttpStatusCode.Conflict, (await client.DeleteAsync(Products + "/A")).StatusCode);

        var page = await client.GetFromJsonAsync<JsonElement>(Products + "?organizationId=" + shop.Second);
        Assert.Equal(["A", "B", "C", "D"], page.GetProperty("items").Deserialize<string[]>()!);
        Assert.Equal(15, page.GetProperty("sum").GetInt32());
    }
}
