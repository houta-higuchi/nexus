using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductFieldTests
{
    private const string Cards = "/api/iam/products/cards";
    private const string List = "Browse/IAM.Product.Cards/Product/Read/List";
    private const string Detail = "Browse/IAM.Product.Card/Product/Read/Detail";
    private const string Edit = "Browse/IAM.Product.Edit/Product/Edit/Load";
    private const string Visibility = "Browse/IAM.Product.Edit/Product/Read/Visibility";

    public ProductFieldTests()
    {
    }

    [Fact]
    public async Task Role_reads_are_scoped_to_the_published_use_and_the_matching_row()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        async Task GrantAsync(string role, bool supervisor)
        {
            var path = shop.Features(role);
            var state = await shop.Admin.GetFromJsonAsync<JsonElement>(path);
            var choices = state.GetProperty("readOptions");
            Assert.Equal(["hidden", "plain"], choices.GetProperty(List + "/costAmount").Deserialize<string[]>()!);
            Assert.Equal(["hidden", "masked", "plain"], choices.GetProperty(List + "/customerPhone").Deserialize<string[]>()!);
            Assert.False(choices.TryGetProperty(List + "/key", out _));
            var revision = state.GetProperty("revision").GetString();
            var scopes = new Dictionary<string, string> { [List] = "organization", [Detail] = "organization",
                [Visibility] = "organization" };
            if (supervisor) scopes[Edit] = "self";
            var reads = new Dictionary<string, string> { [List + "/customerPhone"] = "masked" };
            if (supervisor) reads[List + "/costAmount"] = "plain";
            Task<HttpResponseMessage> SaveAsync(Dictionary<string, string> fields) =>
                shop.Admin.PutAsJsonAsync(path, new { revision, features = new[] { "Browse" }, scopes, reads = fields });
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(new() { [List + "/key"] = "plain" })).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(new() { [List + "/costAmount"] = "masked" })).StatusCode);
            (await SaveAsync(reads)).EnsureSuccessStatusCode();
            var saved = await shop.Admin.GetFromJsonAsync<JsonElement>(path);
            Assert.Equal("masked", saved.GetProperty("reads").GetProperty(List + "/customerPhone").GetString());
        }

        await GrantAsync("主管", true);
        await GrantAsync("员工", false);
        var page = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards);
        var items = page.GetProperty("items");
        Assert.Equal(4, page.GetProperty("total").GetInt32());
        Assert.Equal(3000m, items[0].GetProperty("costAmount").GetDecimal());
        Assert.Equal("138****5678", items[0].GetProperty("customerPhone").GetString());
        Assert.False(items[1].TryGetProperty("costAmount", out _));
        Assert.Equal(JsonValueKind.Null, items[3].GetProperty("costAmount").ValueKind);
        Assert.Equal(["IAM.Product.Card"], items[1].GetProperty("allowedActions").Deserialize<string[]>()!);
        Assert.Equal(["IAM.Product.Card", "IAM.Product.Edit"], items[3].GetProperty("allowedActions").Deserialize<string[]>()!);
        var detail = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards + "/A");
        Assert.Equal("A", detail.GetProperty("name").GetString());
        Assert.False(detail.TryGetProperty("costAmount", out _));
        Assert.False(detail.TryGetProperty("customerPhone", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync("/api/iam/products/edit/B")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await shop.Gateway.GetAsync("/api/iam/products/edit/D")).StatusCode);
        var audit = await shop.Admin.GetStringAsync("/api/iam/audit");
        Assert.Contains("RoleFeaturesChanged", audit);
        Assert.DoesNotContain("13812345678", page.ToString() + detail + audit);
        await shop.GrantAsync("主管", new() { [List] = "organization" }, "Browse");
        page = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards);
        Assert.False(page.GetProperty("items")[0].TryGetProperty("costAmount", out _));
    }
}
