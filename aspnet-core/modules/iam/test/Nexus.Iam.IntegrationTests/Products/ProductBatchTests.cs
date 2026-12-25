using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductBatchTests
{
    private const string Products = "/api/iam/products";
    private const string Edit = Products + "/batch/update";
    private const string List = "Browse/IAM.Product.List/Product/Read/List";
    private const string Save = "Update/IAM.Product.BatchUpdate/Product/Edit/Save";

    public ProductBatchTests()
    {
    }

    [Fact]
    public async Task Conditional_update_counts_only_changed_rows_inside_the_edit_scope()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await shop.GrantAsync("主管", new() { [List] = "organization", [Save] = "organization" }, "Browse", "Update");
        await shop.GrantAsync("员工", new() { [List] = "organization" }, "Browse");

        var input = new { minQuantity = 2, changes = new { quantity = 10 } };
        var response = await shop.Gateway.PostAsJsonAsync(Edit, input);
        Assert.Equal(1, await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<int>());
        Assert.Equal(11, await SumAsync(shop, shop.First));
        Assert.Equal(6, await SumAsync(shop, shop.Second));
        response = await shop.Gateway.PostAsJsonAsync(Edit, input);
        Assert.Equal(0, await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<int>());
    }

    [Fact]
    public async Task Explicit_updates_require_every_id_and_roll_back_if_one_product_moves()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await shop.GrantAsync("主管", new()
        {
            [List] = "organization", [Save] = "self",
            ["Update/IAM.Product.BatchUpdate/Product/Read/Visibility"] = "organization"
        }, "Browse", "Update");
        await shop.GrantAsync("员工", new()
        {
            [List] = "organization", ["Transfer/IAM.Product.Transfer/Product/Transfer/Target"] = "organization"
        }, "Browse", "Transfer");
        Task<HttpResponseMessage> UpdateAsync(params string[] ids) =>
            shop.Gateway.PostAsJsonAsync(Edit, new { ids, changes = new { quantity = 100 } });

        foreach (var id in new[] { "B", "missing", "E" })
        {
            var rejected = await UpdateAsync("D", id);
            Assert.Equal(HttpStatusCode.NotFound, rejected.StatusCode);
            var body = await rejected.Content.ReadAsStringAsync();
            Assert.DoesNotContain("13912346789", body);
            Assert.DoesNotContain("4200", body);
            Assert.DoesNotContain(shop.Second.ToString(), body);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await UpdateAsync("A", "D")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.PostAsJsonAsync(Edit, new
        {
            ids = new[] { "D" }, changes = new { quantity = 20, organizationId = shop.Second }
        })).StatusCode);
        Assert.Equal(9, await SumAsync(shop, shop.First));
        Assert.Equal(6, await SumAsync(shop, shop.Second));

        await shop.GrantAsync("主管", new()
        {
            [List] = "organization", [Save] = "organization",
            ["Transfer/IAM.Product.Transfer/Product/Transfer/Source"] = "organization"
        }, "Browse", "Update", "Transfer");
        shop.BeforeNextSave(async () => (await shop.Gateway.PostAsJsonAsync(Products + "/D/transfer",
            new { organizationId = shop.Second })).EnsureSuccessStatusCode());
        Assert.Equal(HttpStatusCode.Conflict, (await UpdateAsync("A", "D")).StatusCode);
        Assert.Equal(1, await SumAsync(shop, shop.First));
        Assert.Equal(14, await SumAsync(shop, shop.Second));
        var repeated = await UpdateAsync("A", "A");
        Assert.Equal(1, await repeated.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<int>());
        Assert.Equal(100, await SumAsync(shop, shop.First));
    }

    [Fact]
    public async Task Batch_delete_preserves_the_whole_set_on_denial_or_conflict_and_counts_unique_deletions()
    {
        const string remove = "Delete/IAM.Product.BatchDelete/Product/Delete/Original";
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await shop.GrantAsync("主管", new()
        {
            [List] = "organization", [remove] = "organization",
            ["Transfer/IAM.Product.Transfer/Product/Transfer/Source"] = "organization"
        }, "Browse", "Delete", "Transfer");
        await shop.GrantAsync("员工", new()
        {
            [List] = "organization", ["Transfer/IAM.Product.Transfer/Product/Transfer/Target"] = "organization"
        }, "Browse", "Transfer");
        Task<HttpResponseMessage> DeleteAsync(object input) =>
            shop.Gateway.PostAsJsonAsync(Products + "/batch/delete", input);

        Assert.Equal(HttpStatusCode.BadRequest, (await DeleteAsync(new { ids = Array.Empty<string>() })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await DeleteAsync(new { ids = new[] { "D" }, minQuantity = 0 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await DeleteAsync(new { minQuantity = 0, changes = new { quantity = 10 } })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await DeleteAsync(new { ids = new[] { "A", "B" } })).StatusCode);
        Assert.Equal(9, await SumAsync(shop, shop.First));
        Assert.Equal(6, await SumAsync(shop, shop.Second));

        shop.BeforeNextSave(async () => (await shop.Gateway.PostAsJsonAsync(Products + "/D/transfer",
            new { organizationId = shop.Second })).EnsureSuccessStatusCode());
        Assert.Equal(HttpStatusCode.Conflict, (await DeleteAsync(new { minQuantity = 0 })).StatusCode);
        Assert.Equal(1, await SumAsync(shop, shop.First));
        Assert.Equal(14, await SumAsync(shop, shop.Second));

        await shop.GrantAsync("员工", new() { [List] = "organization", [remove] = "self" }, "Browse", "Delete");
        var repeated = await DeleteAsync(new { ids = new[] { "D", "D" } });
        Assert.Equal(1, await repeated.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<int>());
        var conditional = await DeleteAsync(new { minQuantity = 2 });
        Assert.Equal(1, await conditional.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<int>());
        var remaining = await shop.Gateway.GetFromJsonAsync<JsonElement>(Products);
        Assert.Equal(["A", "B"], remaining.GetProperty("items").Deserialize<string[]>()!);
    }

    private static async Task<int> SumAsync(ProductFixture shop, Guid organization) =>
        (await shop.Gateway.GetFromJsonAsync<JsonElement>(Products + "?organizationId=" + organization))
        .GetProperty("sum").GetInt32();
}
