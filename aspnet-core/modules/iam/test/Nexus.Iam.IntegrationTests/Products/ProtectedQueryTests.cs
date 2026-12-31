using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProtectedQueryTests
{
    private const string Products = "/api/iam/products";
    private const string Cards = Products + "/cards";

    public ProtectedQueryTests()
    {
    }

    [Fact]
    public async Task Warm_cards_and_preloaded_entities_obey_the_next_callers_row_and_field_permissions()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        const string card = "Browse/IAM.Product.Card/Product/Read/Detail";
        const string list = "Browse/IAM.Product.Cards/Product/Read/List";
        const string detail = "Browse/IAM.Product.Detail/Product/Read/Detail";
        var client = shop.Gateway;
        var reader = client.DefaultRequestHeaders.GetValues("Cookie").Single();
        client.DefaultRequestHeaders.Remove("Cookie");
        var analyst = await shop.AnalystTicketAsync();
        void Use(string ticket)
        {
            client.DefaultRequestHeaders.Remove("Cookie");
            client.DefaultRequestHeaders.Add("Cookie", ticket);
        }

        var path = shop.Features("分析员");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        var scopes = new Dictionary<string, string> { [card] = "all", [list] = "all", [detail] = "all" };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, scopes,
            reads = new Dictionary<string, string> { [card + "/costAmount"] = "plain", [card + "/customerPhone"] = "plain" }
        })).EnsureSuccessStatusCode();
        await shop.GrantAsync("主管", new() { [card] = "organization", [list] = "organization",
            [detail] = "organization" }, "Browse");

        Use(analyst);
        var wide = await client.GetFromJsonAsync<JsonElement>(Cards + "/A");
        Assert.Equal(3000m, wide.GetProperty("costAmount").GetDecimal());
        Assert.Equal("13812345678", wide.GetProperty("customerPhone").GetString());
        Assert.True(JsonElement.DeepEquals(wide, await client.GetFromJsonAsync<JsonElement>(Cards + "/A")));
        Assert.True(shop.CardCacheHits > 0);
        Assert.Equal(4200m, (await client.GetFromJsonAsync<JsonElement>(Cards + "/B")).GetProperty("costAmount").GetDecimal());
        Assert.Equal(5, (await client.GetFromJsonAsync<JsonElement>(Cards)).GetProperty("total").GetInt32());

        var hits = shop.CardCacheHits;
        Use(reader);
        await shop.PreloadAsync("B");
        foreach (var route in new[] { Cards + "/B", Products + "/detail/B" })
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(route)).StatusCode);
        var narrow = await client.GetFromJsonAsync<JsonElement>(Cards + "/A");
        Assert.Equal("A", narrow.GetProperty("name").GetString());
        Assert.False(narrow.TryGetProperty("customerPhone", out _));
        Assert.False(narrow.TryGetProperty("costAmount", out _));
        var items = (await client.GetFromJsonAsync<JsonElement>(Cards)).GetProperty("items");
        Assert.Equal(["A", "D"], items.EnumerateArray().Select(i => i.GetProperty("name").GetString()));

        Use(analyst);
        await shop.GrantAsync("分析员", scopes, "Browse");
        var redacted = await client.GetFromJsonAsync<JsonElement>(Cards + "/A");
        Assert.True(JsonElement.DeepEquals(narrow, redacted));
        await shop.GrantAsync("分析员", new(), "Browse");
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(Cards + "/B")).StatusCode);
        Assert.Equal(0, (await client.GetFromJsonAsync<JsonElement>(Cards)).GetProperty("total").GetInt32());
        Assert.Equal(hits, shop.CardCacheHits);
    }

    [Fact]
    public async Task Registered_search_matches_the_list_and_unsupported_commands_fail_closed()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        const string list = "Browse/IAM.Product.List/Product/Read/List";
        await shop.GrantAsync("主管", new() { [list] = "organization" }, "Browse");
        await shop.GrantAsync("员工", new() { [list] = "self" }, "Browse");
        var client = shop.Gateway;
        async Task CompareAsync(string query, int count, int sum, params string[] names)
        {
            var ordinary = await client.GetFromJsonAsync<JsonElement>(Products + "?" + query);
            var special = await client.GetFromJsonAsync<JsonElement>(Products + "?command=search&" + query);
            Assert.True(JsonElement.DeepEquals(ordinary, special));
            Assert.Equal(count, special.GetProperty("total").GetInt32());
            Assert.Equal(sum, special.GetProperty("sum").GetInt32());
            Assert.Equal(names, special.GetProperty("items").Deserialize<string[]>()!);
        }

        await CompareAsync("skip=0", 3, 13, "A", "C", "D");
        await CompareAsync("skip=1&take=1", 3, 13, "C");
        await CompareAsync("term=C", 1, 4, "C");
        await CompareAsync("term=B", 0, 0);
        await CompareAsync("term=%25", 0, 0);
        await CompareAsync("term=_", 0, 0);
        await CompareAsync("organizationId=" + shop.Second, 1, 4, "C");
        foreach (var command in new[] { "sql", "procedure", "unregistered", "search&command=sql" })
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Products + "?command=" + command)).StatusCode);
    }
}
