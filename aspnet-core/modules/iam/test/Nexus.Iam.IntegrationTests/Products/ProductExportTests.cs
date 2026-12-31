using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductExportTests
{
    private const string Path = "/api/iam/products/export";
    private const string List = "Browse/IAM.Product.Cards/Product/Read/List";
    private const string Download = "Export/IAM.Product.Export/Product/Export/Download";
    private const string Phone = Download + "/customerPhone";
    private const string Cost = Download + "/costAmount";

    public ProductExportTests()
    {
    }

    private static async Task<RoleFeaturesDto> ReadRoleAsync(HttpClient admin, string path, params string[] expected)
    {
        var role = await admin.GetFromJsonAsync<RoleFeaturesDto>(path);
        Assert.NotNull(role);
        Assert.Equal([Cost, Phone], role.ExportOptions.Order());
        Assert.Equal(expected, role.Exports);
        return role;
    }

    [Fact]
    public async Task Export_uses_its_own_feature_and_rechecks_scope_and_columns_after_selection()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        foreach (var role in new[] { "主管", "员工" })
            await shop.GrantAsync(role, new() { [List] = "organization" }, "Browse");
        var list = await shop.Gateway.GetFromJsonAsync<JsonElement>("/api/iam/products/cards");
        Assert.Equal(4, list.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(Path + "?field=name")).StatusCode);
        var path = shop.Features("主管");
        var state = await ReadRoleAsync(shop.Admin, path);
        var scopes = new Dictionary<string, string> { [List] = "organization", [Download] = "organization" };
        var reads = new Dictionary<string, string> { [Phone] = "masked", [Cost] = "plain" };
        Task<HttpResponseMessage> SaveAsync(HttpClient user, params string[] exports) =>
            user.PutAsJsonAsync(path, new { revision = state.Revision, features = new[] { "Browse", "Export" },
                scopes, reads, exports });
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(shop.Admin, List + "/customerPhone")).StatusCode);
        (await SaveAsync(shop.Admin, Phone)).EnsureSuccessStatusCode();
        state = await ReadRoleAsync(shop.Admin, path, Phone);
        var options = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + "?options=true");
        Assert.Equal(["name", "customerPhone"], options.GetProperty("fields").Deserialize<string[]>()!);
        Assert.Empty(options.GetProperty("items").EnumerateArray());
        foreach (var column in new[] { "costAmount", "key", "profit" })
            Assert.Equal(HttpStatusCode.Forbidden,
                (await shop.Gateway.GetAsync(Path + "?field=name&field=" + column)).StatusCode);
        const string selected = Path + "?field=name&field=customerPhone";
        var file = await shop.Gateway.GetFromJsonAsync<JsonElement>(selected);
        Assert.True(JsonElement.DeepEquals(JsonDocument.Parse("""
            {"fields":["name","customerPhone"],"total":2,"items":[
                {"name":"A","customerPhone":"138****5678"},{"name":"D","customerPhone":null}]}
            """).RootElement, file), file.ToString());

        using var policy = await shop.PolicyOperatorAsync();
        var ownRole = await shop.Gateway.GetFromJsonAsync<RoleFeaturesDto>(path);
        Assert.Equal(state.Revision, ownRole!.Revision);
        Assert.Equal(HttpStatusCode.Forbidden, (await SaveAsync(shop.Gateway, Phone, Cost)).StatusCode);
        (await SaveAsync(shop.Admin, Cost)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(selected)).StatusCode);
        var updated = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + "?field=costAmount");
        Assert.Equal(3000m, updated.GetProperty("items")[0].GetProperty("costAmount").GetDecimal());
        Assert.False(updated.GetProperty("items")[0].TryGetProperty("name", out _));
        const string boundary = "/api/iam/applications/IAM/modules/Goods/mandatory-policies/Product";
        (await policy.PutAsJsonAsync(boundary, new
        {
            version = 0, executor = "Clearance", companyId = shop.First, maximumLevel = 1
        })).EnsureSuccessStatusCode();
        var restricted = await shop.Gateway.GetFromJsonAsync<JsonElement>(Path + "?field=name");
        Assert.Equal("D", Assert.Single(restricted.GetProperty("items").EnumerateArray()).GetProperty("name").GetString());
    }
}
