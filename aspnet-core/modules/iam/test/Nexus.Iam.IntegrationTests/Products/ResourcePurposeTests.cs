using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ResourcePurposeTests
{
    private const string Products = "/api/iam/products";

    public ResourcePurposeTests()
    {
    }

    [Fact]
    public async Task Parent_and_direct_part_queries_require_a_visible_product_even_with_global_part_access()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        await shop.GrantAsync("Reader", new()
        {
            ["Browse/IAM.Product.Parts/ProductPart/Read/Contents"] = "all",
            ["Browse/IAM.Product.Part/ProductPart/Read/Contents"] = "all"
        }, "Browse");
        const string direct = Products + "/parts/";
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(direct + "1")).StatusCode);
        await shop.GrantAsync("主管", new()
        {
            ["Browse/IAM.Product.Parts/Product/Read/Contents"] = "organization",
            ["Browse/IAM.Product.Part/Product/Read/Contents"] = "organization"
        }, "Browse");
        var linked = await client.GetFromJsonAsync<JsonElement[]>(Products + "/contents/by-product/A");
        var part = Assert.Single(linked!);
        Assert.Equal("螺母", Assert.Single(part.EnumerateObject()).Value.GetString());
        Assert.True(JsonElement.DeepEquals(part, await client.GetFromJsonAsync<JsonElement>(direct + "1")));
        Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>(Products + "/contents/by-product/B"))!);
        foreach (var id in new[] { 2, 3, 4, 5, 999 })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(direct + id)).StatusCode);

        await shop.GrantAsync("Reader", new()
        {
            ["Browse/IAM.Product.Part/ProductPart/Read/Contents"] = "all",
            ["Browse/IAM.Product.Part/Product/Read/Contents"] = "all"
        }, "Browse");
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(direct + "2")).StatusCode);
        // An absent parent, a cross-tenant parent and a cross-tenant child remain unavailable.
        foreach (var id in new[] { 3, 4, 5 })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(direct + id)).StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<JsonElement[]>(Products + "/contents/by-product/A"))!);
    }

    [Fact]
    public async Task Order_customer_summary_filters_rows_independently_and_cannot_read_or_write_address()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        const string target = "Create/IAM.Product.Order/ProductOrder/Create/Target";
        const string summary = "Create/IAM.Product.Order/OrderingCustomer/Read/Summary";
        const string detail = "Browse/IAM.Product.Customer/OrderingCustomer/Read/Detail";
        const string orders = Products + "/orders/";
        const string customers = Products + "/customers/";
        await shop.GrantAsync("Reader", new() { [detail] = "all", [target] = "all" }, "Create", "Browse");
        var full = await client.GetFromJsonAsync<JsonElement>(customers + "1");
        Assert.Equal("一厂路", full.GetProperty("address").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(orders + "O1/1", new { })).StatusCode);

        await shop.GrantAsync("主管", new() { [summary] = "organization" }, "Create");
        var response = await client.PostAsJsonAsync(orders + "O1/1?purpose=Detail", new { });
        response.EnsureSuccessStatusCode();
        var value = await response.Content.ReadFromJsonAsync<JsonElement>();
        var field = Assert.Single(value.EnumerateObject());
        Assert.Equal("name", field.Name);
        Assert.Equal("客户甲", field.Value.GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(customers + "2")).StatusCode);
        foreach (var id in new[] { 2, 99 })
            Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsJsonAsync(orders + "O2/" + id, new { })).StatusCode);

        foreach (var fields in new object[] { new { address = "改写地址" }, new { address = (string?)null },
                     new { organizationId = shop.Second }, new { name = "改写名称" } })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(orders + "O2/1", fields)).StatusCode);
        Assert.True(JsonElement.DeepEquals(full, await client.GetFromJsonAsync<JsonElement>(customers + "1")));
        (await client.PostAsJsonAsync(orders + "O2/1", new { })).EnsureSuccessStatusCode();
    }
}
