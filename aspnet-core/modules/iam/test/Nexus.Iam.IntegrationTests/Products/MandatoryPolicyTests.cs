using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class MandatoryPolicyTests
{
    public MandatoryPolicyTests()
    {
    }

    [Fact]
    public async Task Only_dedicated_operators_can_change_the_boundary_and_new_requests_apply_it_to_all_ranges()
    {
        const string endpoint = "/api/iam/applications/IAM/modules/Goods/mandatory-policies/Product";
        const string products = "/api/iam/products";
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var client = shop.Gateway;

        await shop.GrantAsync("Reader", new()
        {
            ["Browse/IAM.Product.Part/ProductPart/Read/Contents"] = "all",
            ["Browse/IAM.Product.Part/Product/Read/Contents"] = "all",
            ["Browse/IAM.Product.List/Product/Read/List"] = "all",
            ["Browse/IAM.Product.Detail/Product/Read/Detail"] = "all",
            ["Update/IAM.Product.Update/Product/Edit/Save"] = "all",
            ["Update/IAM.Product.Update/Product/Read/Visibility"] = "all",
            ["Transfer/IAM.Product.Transfer/Product/Transfer/Source"] = "all",
            ["Transfer/IAM.Product.Transfer/Product/Transfer/Target"] = "all",
            ["Create/IAM.Product.Create/Product/Create/Target"] = "all"
        }, "Browse", "Update", "Transfer", "Create");
        async Task<string[]> ItemsAsync() => (await client.GetFromJsonAsync<JsonElement>(products))
            .GetProperty("items").Deserialize<string[]>()!;
        Assert.Equal(["A", "B", "C", "D", "F"], await ItemsAsync());
        var rule = new { version = 0, executor = "Clearance", companyId = shop.First, maximumLevel = 1 };
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Admin.PutAsJsonAsync(endpoint, rule)).StatusCode);
        using var admin = await shop.PolicyOperatorAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(endpoint, rule)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/iam/roles",
            new { name = "越级授权", permissions = new[] { "IAM.MandatoryPolicies" } })).StatusCode);
        var operatorRole = (await shop.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(role => role.GetProperty("name").GetString() == "强制策略管理").GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"/api/iam/roles/{operatorRole}")).StatusCode);
        var reader = (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync($"/api/iam/users/{reader}/roles",
            new { roles = new[] { "Reader", "强制策略管理" } })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(endpoint,
            rule with { executor = "Unregistered" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(endpoint,
            new { rule.version, rule.executor, rule.companyId })).StatusCode);
        (await admin.PutAsJsonAsync(endpoint, rule)).EnsureSuccessStatusCode();
        Assert.Equal(["D"], await ItemsAsync());
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(products + "/parts/1")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(endpoint, rule)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync(endpoint,
            rule with { version = 1, maximumLevel = 9 })).StatusCode);
        Assert.False((await client.DeleteAsync(endpoint)).IsSuccessStatusCode);
        foreach (var name in new[] { "A", "B" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(products + "/detail/" + name)).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(products + "/" + name, new { quantity = 9 })).StatusCode);
        }
        (await client.PutAsJsonAsync(products + "/D", new { quantity = 7 })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(products + "/D/transfer",
            new { organizationId = shop.Second })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(products + "?organizationId=" + shop.Second,
            new { name = "G", quantity = 1 })).StatusCode);
        Assert.Equal(["D"], await ItemsAsync());
        var state = await admin.GetFromJsonAsync<JsonElement>(endpoint);
        Assert.Equal(1, state.GetProperty("version").GetInt32());
        (await admin.PutAsJsonAsync(endpoint, rule with { version = 1, maximumLevel = 2 })).EnsureSuccessStatusCode();
        Assert.Equal(["A", "D"], await ItemsAsync());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(products + "/parts/1")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync(products + "/parts/2")).StatusCode);
        var actor = (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=policy-operator"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var audit = await shop.Admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, e => e.GetProperty("action").GetString() == "MandatoryPolicyChanged"
            && e.GetProperty("actorId").GetGuid() == actor && e.GetProperty("target").GetString() == "Goods/Product"
            && e.GetProperty("after").GetString()!.Contains("v2"));

        // A factory delegation covers shared role policies only, never the global resource ceiling.
        var delegated = new SetDelegationInput([reader], [shop.First], [], [], ["IAM"], [], null, null, 0);
        (await shop.Admin.PutAsJsonAsync($"/api/iam/delegations/{actor}", delegated)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(endpoint)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.PutAsJsonAsync(endpoint,
            rule with { version = 2, maximumLevel = 10 })).StatusCode);
    }
}
