using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class CustomerIntegrityTests
{
    private const string Customers = "/api/iam/products/customers";
    private const string Create = "Create/IAM.Product.CustomerCreate/OrderingCustomer/Create/Target";
    private const string Detail = "Browse/IAM.Product.Customer/OrderingCustomer/Read/Detail";

    public CustomerIntegrityTests()
    {
    }

    [Fact]
    public async Task A_hidden_code_conflicts_without_disclosing_a_customer_or_granting_read_access()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        await shop.GrantAsync("主管", new() { [Detail] = "organization" }, "Browse", "Create");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Customers + "/2")).StatusCode);
        var duplicate = new { code = "C2", name = "录入客户" };
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Customers, duplicate)).StatusCode);

        await shop.GrantAsync("主管", new() { [Detail] = "organization", [Create] = "organization" }, "Browse", "Create");
        await AssertDuplicateAsync(await client.PostAsJsonAsync(Customers, duplicate));
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Customers + "/2")).StatusCode);
        var other = new { code = "C3", name = "录入客户" };
        // C3 belongs to another tenant. Only the two requests in our tenant compete.
        HttpResponseMessage? concurrent = null;
        // The first request has passed authorization when a second request commits the same key.
        shop.BeforeNextSave(async () =>
            concurrent = await client.PostAsJsonAsync(Customers, other));
        await AssertDuplicateAsync(await client.PostAsJsonAsync(Customers, other));
        Assert.NotNull(concurrent);
        Assert.Equal(HttpStatusCode.NoContent, concurrent.StatusCode);
        await AssertDuplicateAsync(await client.PostAsJsonAsync(Customers, other));
    }

    [Fact]
    public async Task A_hidden_order_prevents_deleting_its_customer_without_disclosing_the_reference()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;
        const string delete = "Delete/IAM.Product.CustomerDelete/OrderingCustomer/Delete/Original";
        await shop.GrantAsync("主管", new() { [Detail] = "organization", [delete] = "organization" }, "Browse", "Delete");
        foreach (var id in new[] { 2, 3, 999 })
            Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(Customers + "/" + id)).StatusCode);

        var before = await client.GetFromJsonAsync<JsonElement>(Customers + "/1");
        var response = await client.DeleteAsync(Customers + "/1");
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["code", "message"], error.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Nexus.Iam:RecordInUse", error.GetProperty("code").GetString());
        Assert.Equal("记录仍被引用，无法删除", error.GetProperty("message").GetString());
        Assert.True(JsonElement.DeepEquals(before, await client.GetFromJsonAsync<JsonElement>(Customers + "/1")));

        await shop.GrantAsync("员工", new() { [Detail] = "organization", [delete] = "organization" }, "Browse", "Delete");
        (await client.DeleteAsync(Customers + "/2")).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Customers + "/2")).StatusCode);
    }

    private static async Task AssertDuplicateAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var error = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(["code", "message"], error.EnumerateObject().Select(p => p.Name).Order());
        Assert.Equal("Nexus.Iam:DuplicateRecord", error.GetProperty("code").GetString());
        Assert.Equal("记录已存在，请检查后重试", error.GetProperty("message").GetString());
    }
}
