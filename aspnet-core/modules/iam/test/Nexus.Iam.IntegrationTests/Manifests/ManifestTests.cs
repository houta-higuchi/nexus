using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Manifests;

public sealed class ManifestTests
{
    private const string Publish = "/authorization/v1/applications/Shop/modules/Goods/manifest";
    private const string Catalog = "/api/iam/applications/Shop/modules/Goods/manifest";
    private static readonly string Product =
        System.IO.File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "product-manifest.json"));

    public ManifestTests()
    {
    }

    private static HttpClient Publisher(AdminFixture fixture, string name, string module)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var key = $"Authorization:Publishers:{name}:";
        fixture.Settings[key + "Application"] = "Shop";
        fixture.Settings[key + "Module"] = module;
        fixture.Settings[key + "TokenHash"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        var api = fixture.Api();
        api.DefaultRequestHeaders.Authorization = new("Bearer", token);
        return api;
    }

    private static async Task<HttpClient> RegisterAsync(AdminFixture fixture)
    {
        await fixture.StartAsync();
        var admin = (await fixture.LoginAsync()).Api;
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Catalog)).StatusCode);
        await fixture.GrantAsync("IAM.Applications", "IAM.Roles", "IAM.Audit");
        (await admin.PostAsJsonAsync("/api/iam/applications",
            new { code = "Shop", name = "商店", home = "https://shop.example.org/", enabled = true }))
            .EnsureSuccessStatusCode();
        return admin;
    }

    [Fact]
    public async Task Publish_product_and_read_owned_catalog_without_changing_role_grants()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var publisher = Publisher(fixture, "release", "Goods");
        var roles = await admin.GetStringAsync("/api/iam/roles");
        using var response = await publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Product));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var revision = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("1.0.0", revision.GetProperty("moduleVersion").GetString());
        Assert.Equal("r1", revision.GetProperty("revision").GetString());
        foreach (var code in new[] { "Product.GetList", "Product", "Product.View" })
        {
            var catalog = await admin.GetFromJsonAsync<JsonElement>(Catalog + "?code=" + code);
            Assert.Equal("Shop", catalog.GetProperty("application").GetString());
            Assert.Equal("Goods", catalog.GetProperty("module").GetString());
            Assert.Equal("r1", catalog.GetProperty("revision").GetString());
            Assert.True(JsonElement.DeepEquals(JsonSerializer.Deserialize<JsonElement>(Product), catalog.GetProperty("manifest")));
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Catalog + "?code=Unknown")).StatusCode);
        Assert.Equal(roles, await admin.GetStringAsync("/api/iam/roles"));
    }

    [Fact]
    public async Task Invalid_publishers_and_incomplete_declarations_cannot_activate_a_catalog()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var publisher = Publisher(fixture, "release", "Goods");
        using var unbound = Publisher(fixture, "unbound", "");
        using var anonymous = fixture.Api();

        async Task Reject(HttpClient client, JsonNode? body, HttpStatusCode status)
        {
            using var rejected = await client.PutAsJsonAsync(Publish, body);
            Assert.Equal(status, rejected.StatusCode);
            var error = await rejected.Content.ReadFromJsonAsync<JsonElement>();
            Assert.NotEmpty(error.GetProperty("code").GetString()!);
            Assert.NotEmpty(error.GetProperty("correlationId").GetString()!);
        }

        await Reject(anonymous, JsonNode.Parse(Product), HttpStatusCode.Unauthorized);
        await Reject(admin, JsonNode.Parse(Product), HttpStatusCode.Unauthorized);
        await Reject(unbound, JsonNode.Parse(Product), HttpStatusCode.Forbidden);
        foreach (Action<JsonNode> invalidate in new Action<JsonNode>[]
        {
            m => m["module"] = "other",
            m => m["schemaVersion"] = "2.0",
            m => m["apis"]![0]!.AsObject().Remove("enabled"),
            m => m["apis"]![0]!["linkedFeatures"] = "Missing",
            m => m["apis"]![0]!["uses"] = new JsonArray(),
            m => m["apis"]![0]!["uses"]![0]!.AsObject().Remove("fieldCeiling"),
            m => m["apis"]![0]!["uses"]![0]!.AsObject().Remove("purpose"),
            m => m["apis"]![0]!["uses"]![0]!["resource"] = "Missing",
            m => m["resources"]![0]!["fields"]![0]!.AsObject().Remove("type"),
            m => m["resources"]![0]!["fields"]![0]!["code"] = "other",
            m => m["resources"]![0]!["classification"] = "unknown",
            m => m["resources"]![0]!["parent"] = "Product",
            m => m["apis"]!.AsArray().Add(m["apis"]![0]!.DeepClone())
        })
        {
            var invalid = JsonNode.Parse(Product)!;
            invalidate(invalid);
            await Reject(publisher, invalid, HttpStatusCode.BadRequest);
        }
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Catalog)).StatusCode);
    }

    [Fact]
    public async Task Replicas_activate_once_and_record_replays_and_cross_module_denials()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var publisher = Publisher(fixture, "release", "Goods");
        using var other = Publisher(fixture, "inventory", "Stock");
        using var replica = await fixture.ReplicaAsync(publisher);
        var roles = await admin.GetStringAsync("/api/iam/roles");
        var reordered = JsonNode.Parse(Product)!.AsObject();
        reordered.Remove("baseRevision");
        reordered.Add("baseRevision", "0");

        var responses = await Task.WhenAll(publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Product)),
            replica.PutAsJsonAsync(Publish, reordered));
        foreach (var response in responses)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            var receipt = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("r1", receipt.GetProperty("revision").GetString());
            response.Dispose();
        }

        var before = await admin.GetStringAsync(Catalog);
        var changed = JsonNode.Parse(Product)!;
        changed["features"]![0]!["name"] = "其他用途";
        using var rejected = await other.PutAsJsonAsync(Publish, changed);
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
        using var conflict = await publisher.PutAsJsonAsync(Publish, changed);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
        Assert.Equal(before, await admin.GetStringAsync(Catalog));
        Assert.Equal(roles, await admin.GetStringAsync("/api/iam/roles"));

        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        JsonElement Event(string action) => Assert.Single(audit!, item => item.GetProperty("action").GetString() == action);
        Assert.Equal("release", Event("ManifestPublished").GetProperty("actor").GetString());
        Assert.Equal("release", Event("ManifestReplayed").GetProperty("actor").GetString());
        var denial = Event("ManifestDenied");
        Assert.Equal("inventory", denial.GetProperty("actor").GetString());
        Assert.Equal("拒绝", denial.GetProperty("result").GetString());
        Assert.Equal("Shop", denial.GetProperty("application").GetString());
        Assert.Equal("Goods", denial.GetProperty("target").GetString());
    }
}
