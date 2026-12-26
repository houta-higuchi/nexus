using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductQueryPermissionTests
{
    private const string Cards = "/api/iam/products/cards";
    private const string List = "Browse/IAM.Product.Cards/Product/Read/List";
    private const string Cost = List + "/costAmount";
    private const string Filter = Cost + "/filter";
    private const string Sort = Cost + "/sort";
    private const string Aggregate = Cost + "/aggregate";

    public ProductQueryPermissionTests()
    {
    }

    private static async Task<RoleFeaturesDto> RoleAsync(HttpClient admin, string path, params string[] expected)
    {
        var state = await admin.GetFromJsonAsync<RoleFeaturesDto>(path);
        Assert.NotNull(state);
        Assert.Equal([Aggregate, Filter, Sort], state.QueryOptions.Order());
        Assert.Equal(expected.Order(), state.Queries.Order());
        return state;
    }

    [Fact]
    public async Task Cost_queries_require_each_capability_on_the_whole_range_before_filtering_or_paging()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var path = shop.Features("主管");
        var state = await RoleAsync(shop.Admin, path);
        var reads = new Dictionary<string, string> { [Cost] = "plain" };
        Task<HttpResponseMessage> SaveAsync(HttpClient client, params string[] queries) =>
            client.PutAsJsonAsync(path, new { revision = state.Revision, features = new[] { "Browse" },
                scopes = new Dictionary<string, string> { [List] = "organization" }, reads, queries });
        foreach (var invalid in new[] { new[] { Sort, Sort }, new[] { List + "/customerPhone/filter" }, new[] { Cost + "/write" } })
            Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(shop.Admin, invalid)).StatusCode);

        (await SaveAsync(shop.Admin, Filter)).EnsureSuccessStatusCode();
        state = await RoleAsync(shop.Admin, path, Filter);
        var page = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards + "?minCost=1000");
        Assert.Equal(1, page.GetProperty("total").GetInt32());
        Assert.Equal(["filter"], page.GetProperty("costQueries").Deserialize<string[]>()!);
        foreach (var command in new[] { "sort=costAmount", "aggregate=costAmount", "group=costAmount",
                     "minCost=1000&minCost=3000", "sort=customerPhone" })
            Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(Cards + "?" + command)).StatusCode);

        using var policy = await shop.PolicyOperatorAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveAsync(shop.Gateway, Filter, Aggregate)).StatusCode);
        (await SaveAsync(shop.Admin, Filter, Sort, Aggregate)).EnsureSuccessStatusCode();
        state = await RoleAsync(shop.Admin, path, Filter, Sort, Aggregate);
        const string report = Cards + "?sort=costAmount&aggregate=costAmount&group=costAmount&take=1";
        var result = await shop.Gateway.GetFromJsonAsync<JsonElement>(report);
        Assert.Equal(2, result.GetProperty("total").GetInt32());
        Assert.Equal(3000m, result.GetProperty("costTotal").GetDecimal());
        Assert.Equal(2, result.GetProperty("costGroupCount").GetInt32());
        Assert.Equal("A", Assert.Single(result.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());

        await shop.GrantAsync("员工", new() { [List] = "organization" }, "Browse");
        var mixed = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards + "?take=1");
        Assert.Equal(4, mixed.GetProperty("total").GetInt32());
        Assert.Empty(mixed.GetProperty("costQueries").EnumerateArray());
        Assert.Equal(3000m, mixed.GetProperty("items")[0].GetProperty("costAmount").GetDecimal());
        foreach (var command in new[] { "aggregate=costAmount&take=1", "group=costAmount", "minCost=4000", "sort=costAmount" })
            Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(Cards + "?" + command)).StatusCode);

        await shop.GrantAsync("员工", new(), "Browse");
        (await SaveAsync(shop.Admin)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(report)).StatusCode);
    }
}
