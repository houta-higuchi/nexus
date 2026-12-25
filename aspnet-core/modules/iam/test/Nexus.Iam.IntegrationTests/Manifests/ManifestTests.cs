using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.HttpClients.Authorization;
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

    internal static HttpClient Publisher(AdminFixture fixture, string name, string module, string application = "Shop")
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var key = $"Authorization:Publishers:{name}:";
        fixture.Settings[key + "Application"] = application;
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
    public async Task Batch_overrides_are_atomic_across_instances_and_survive_compatible_upgrades()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var replica = await fixture.ReplicaAsync(admin);
        using var publisher = Publisher(fixture, "release", "Goods");
        var manifest = JsonNode.Parse(Gateway.FeatureGrantTests.Manifest)!;
        var apis = manifest["apis"]!.AsArray();
        var second = apis[0]!.DeepClone();
        second["code"] = "Team.Get";
        second["operation"] = "Team.Get";
        second["routes"]![0]!["path"] = "/team/{id}";
        apis.Add(second);
        (await publisher.PutAsJsonAsync(Publish, manifest)).EnsureSuccessStatusCode();
        const string path = Catalog + "/overrides";
        var codes = new[] { "IAM.Role.Get", "Team.Get" };
        var change = new { revision = "r1", codes, disabled = true, subjects = new[] { "user" }, linkedFeatures = "Team.View" };
        Assert.Equal(HttpStatusCode.NotFound, (await admin.PutAsJsonAsync(path, change with
            { codes = new[] { "IAM.Role.Get", "Missing" } })).StatusCode);
        var before = await replica.GetFromJsonAsync<JsonElement>(Catalog);
        Assert.Equal("r1", before.GetProperty("revision").GetString());
        Assert.Empty(before.GetProperty("overrides").EnumerateObject());

        var writes = await Task.WhenAll(admin.PutAsJsonAsync(path, change), replica.PutAsJsonAsync(path, change));
        Assert.Single(writes, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(writes, response => response.StatusCode == HttpStatusCode.Conflict);
        (await admin.PutAsJsonAsync(path, new { revision = "r2", codes, disabled = false })).EnsureSuccessStatusCode();
        manifest["baseRevision"] = "r3";
        manifest["moduleVersion"] = "2";
        apis[1]!["name"] = "团队详情";
        (await publisher.PutAsJsonAsync(Publish, manifest)).EnsureSuccessStatusCode();
        var latest = await replica.GetFromJsonAsync<JsonElement>(Catalog);
        Assert.Equal("r4", latest.GetProperty("revision").GetString());
        foreach (var code in codes)
        {
            var state = latest.GetProperty("overrides").GetProperty(code);
            Assert.False(state.TryGetProperty("enabled", out _));
            Assert.Equal("Team.View", state.GetProperty("linkedFeatures").GetString());
            Assert.Equal("user", state.GetProperty("subjects")[0].GetString());
        }
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Equal(2, audit!.Count(item => item.GetProperty("action").GetString() == "ManifestBatchChanged"));
    }

    [Fact]
    public async Task Discovered_and_external_catalogs_match_and_only_publishers_can_replay_at_startup()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        (await admin.PostAsJsonAsync("/api/iam/applications",
            new { code = "Store", name = "分店", home = "https://store.example.org/", enabled = true }))
            .EnsureSuccessStatusCode();
        using var release = Publisher(fixture, "release", "Goods");
        using var startup = Publisher(fixture, "startup", "Goods", "Store");
        using var client = new HttpClient(fixture.ApiHandler()) { BaseAddress = new Uri("https://iam.example.org/") };
        using var deployment = await release.PutAsJsonAsync(Publish, JsonNode.Parse(Product));
        deployment.EnsureSuccessStatusCode();

        await using var shop = MetadataDiscoveryTests.Shop();
        var manifest = MetadataDiscoveryTests.Discover(shop);
        var token = startup.DefaultRequestHeaders.Authorization!.Parameter!;
        var first = await ManifestPublisher.PublishAsync(client, "Store", "Goods", token, manifest);
        await shop.StartAsync();
        Assert.Equal("r1", first.Revision);
        Assert.Equal("1.0.0", first.ModuleVersion);
        const string store = "/api/iam/applications/Store/modules/Goods/manifest";
        var external = await admin.GetFromJsonAsync<JsonElement>(Catalog);
        var discovered = await admin.GetFromJsonAsync<JsonElement>(store);
        Assert.True(JsonElement.DeepEquals(external.GetProperty("manifest"), discovered.GetProperty("manifest")));

        await using var replica = MetadataDiscoveryTests.Shop();
        var repeated = await ManifestPublisher.PublishAsync(client, "Store", "Goods", token,
            MetadataDiscoveryTests.Discover(replica));
        await replica.StartAsync();
        Assert.Equal(first, repeated);
        var replay = await ManifestPublisher.PublishAsync(client, "Shop", "Goods",
            release.DefaultRequestHeaders.Authorization!.Parameter!, manifest);
        Assert.Equal("r1", replay.Revision);
        var change = JsonNode.Parse(Product)!;
        change["features"]![0]!["name"] = "越权修改";
        var denied = await Assert.ThrowsAsync<HttpRequestException>(() => ManifestPublisher.PublishAsync(
            client, "Store", "Goods", admin.DefaultRequestHeaders.Authorization!.Parameter!,
            JsonSerializer.SerializeToElement(change)));
        Assert.Equal(HttpStatusCode.Unauthorized, denied.StatusCode);
        Assert.True(JsonElement.DeepEquals(discovered, await admin.GetFromJsonAsync<JsonElement>(store)));
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Single(audit!, e => e.GetProperty("action").GetString() == "ManifestReplayed"
            && e.GetProperty("actor").GetString() == "startup");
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

    private static JsonNode Upgrade(string version = "2.0", string revision = "r1")
    {
        var next = JsonNode.Parse(Product)!;
        next["moduleVersion"] = version;
        next["baseRevision"] = revision;
        return next;
    }

    [Fact]
    public async Task Concurrent_upgrades_preserve_historical_manifests_without_reactivating_them()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var publisher = Publisher(fixture, "release", "Goods");
        using var replica = await fixture.ReplicaAsync(publisher);
        (await publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Product))).EnsureSuccessStatusCode();
        var first = Upgrade();
        first["apis"]![0]!["name"] = "新列表";
        first["apis"]![0]!["routes"]![0]!["path"] = "/products";
        var second = first.DeepClone();
        second["moduleVersion"] = "2.1";
        var results = await Task.WhenAll(publisher.PutAsJsonAsync(Publish, first), replica.PutAsJsonAsync(Publish, second));
        Assert.Single(results, result => result.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, result => result.StatusCode == HttpStatusCode.Conflict);
        var receipt = await publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Product));
        Assert.Equal(HttpStatusCode.OK, receipt.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await publisher.PutAsJsonAsync(Publish, Upgrade("1.0.0", "r2"))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await publisher.PutAsJsonAsync(Publish, Upgrade("3.0"))).StatusCode);

        var retired = Upgrade("3.0", "r2");
        retired["apis"] = new JsonArray();
        (await publisher.PutAsJsonAsync(Publish, retired)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(Catalog + "?code=Product.GetList")).StatusCode);
        var previous = await admin.GetFromJsonAsync<JsonNode>(Catalog + "/history/r2");
        Assert.Equal("新列表", previous!["manifest"]!["apis"]![0]!["name"]!.GetValue<string>());
        Assert.Equal("/products", previous["manifest"]!["apis"]![0]!["routes"]![0]!["path"]!.GetValue<string>());
        var current = await admin.GetFromJsonAsync<JsonNode>(Catalog);
        Assert.Equal("r3", current!["revision"]!.GetValue<string>());
    }

    [Fact]
    public async Task Upgrade_reviews_preserve_overrides_and_reject_conflicts_before_activation()
    {
        await using var fixture = new AdminFixture();
        using var admin = await RegisterAsync(fixture);
        using var publisher = Publisher(fixture, "release", "Goods");
        var roles = await admin.GetStringAsync("/api/iam/roles");
        var first = JsonNode.Parse(Product)!;
        first["apis"]![0]!["subjects"] = new JsonArray("user", "service");
        (await publisher.PutAsJsonAsync(Publish, first)).EnsureSuccessStatusCode();
        var url = Catalog + "/overrides/Product.GetList";
        var change = new { revision = "r1", subjects = new[] { "user" }, disabled = true };
        (await admin.PutAsJsonAsync(url, change)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(url, change)).StatusCode);
        var widen = new { revision = "r2", subjects = new[] { "device" }, disabled = false };
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(url, widen)).StatusCode);

        var upgrade = Upgrade("2", "r2");
        var api = upgrade["apis"]![0]!;
        api["name"] = "商品检索";
        api["routes"] = JsonNode.Parse("""
            [{"method":"GET","path":"/items/operations"},
             {"method":"GET","path":"/items/{id}","parameterTypes":{"id":"uuid"}},
             {"method":"POST","path":"/items/{id}","parameterTypes":{"id":"uuid"}},
             {"method":"POST","path":"/items","selector":{"source":"query","name":"op","value":"move"}},
             {"method":"POST","path":"/items","selector":{"source":"query","name":"op","value":"delete"}}]
            """);
        var extra = api.DeepClone();
        extra["code"] = "Product.Detail";
        extra["operation"] = "Product.Get";
        extra["routes"] = JsonNode.Parse("""[{"method":"GET","path":"/detail"}]""");
        extra["enabled"] = false;
        upgrade["apis"]!.AsArray().Add(extra);
        var saved = await admin.GetStringAsync(Catalog);

        async Task Conflict(Action<JsonNode> alter, string code)
        {
            var candidate = upgrade.DeepClone();
            alter(candidate);
            using var rejected = await publisher.PutAsJsonAsync(Publish, candidate);
            Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
            var preview = await admin.PostAsJsonAsync(Catalog + "/preview", candidate);
            preview.EnsureSuccessStatusCode();
            var result = await preview.Content.ReadFromJsonAsync<JsonNode>();
            Assert.Equal(code, result!["conflict"]!.GetValue<string>());
            Assert.Equal(saved, await admin.GetStringAsync(Catalog));
        }

        await Conflict(m => m["apis"]![0]!["subjects"] = new JsonArray("service"), "Nexus.Iam:ManifestOverride");
        await Conflict(m => m["apis"]![1]!["enabled"] = true, "Nexus.Iam:ManifestExpansion");
        await Conflict(m => m["apis"]![0]!["mode"] = "authenticated", "Nexus.Iam:ManifestExpansion");
        await Conflict(m => m["resources"]![0]!["fields"] = new JsonArray(), "Nexus.Iam:ManifestReference");
        await Conflict(m => m["apis"]![1]!["routes"] = JsonNode.Parse(
            """[{"method":"GET","path":"/items/{other}","parameterTypes":{"other":"uuid"}}]"""),
            "Nexus.Iam:ManifestRoute");
        await Conflict(m => m["apis"]![0]!["routes"]![4]!["selector"]!["value"] = "move", "Nexus.Iam:ManifestRoute");
        (await publisher.PutAsJsonAsync(Publish, upgrade)).EnsureSuccessStatusCode();
        var current = await admin.GetFromJsonAsync<JsonNode>(Catalog);
        Assert.Equal("r3", current!["revision"]!.GetValue<string>());
        Assert.Equal("商品检索", current["manifest"]!["apis"]![0]!["name"]!.GetValue<string>());
        Assert.False(current["overrides"]!["Product.GetList"]!["enabled"]!.GetValue<bool>());
        Assert.Equal("user", current["overrides"]!["Product.GetList"]!["subjects"]![0]!.GetValue<string>());
        Assert.Equal(roles, await admin.GetStringAsync("/api/iam/roles"));
    }
}
