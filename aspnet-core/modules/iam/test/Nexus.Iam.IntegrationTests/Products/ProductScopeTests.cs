using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductScopeTests
{
    private const string Publish = "/authorization/v1/applications/IAM/modules/Goods/manifest";

    public ProductScopeTests()
    {
    }

    [Fact]
    public async Task Role_ranges_belong_only_to_published_contributions_and_granted_features()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Goods", "IAM");
        var manifest = await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "product-manifest.json"));
        (await publisher.PutAsJsonAsync(Publish, JsonSerializer.Deserialize<JsonElement>(manifest))).EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        var path = $"/api/iam/roles/{role}/features/IAM";
        var initial = await admin.GetFromJsonAsync<JsonElement>(path);
        const string key = "Product.View/Product.List/Product/Read/List";
        Assert.Equal("Product.View", initial.GetProperty("contributions").GetProperty(key).GetString());
        var revision = initial.GetProperty("revision").GetString();
        Task<HttpResponseMessage> SaveAsync(string use, string scope, params string[] features) =>
            admin.PutAsJsonAsync(path, new { revision, features, scopes = new Dictionary<string, string> { [use] = scope } });
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(key, "all")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(key + "2", "all", "Product.View")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync(key, "any", "Product.View")).StatusCode);
        (await SaveAsync(key, "self", "Product.View")).EnsureSuccessStatusCode();
        var updated = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("self", updated.GetProperty("scopes").GetProperty(key).GetString());
        Assert.NotEqual(revision, updated.GetProperty("revision").GetString());
    }
}
