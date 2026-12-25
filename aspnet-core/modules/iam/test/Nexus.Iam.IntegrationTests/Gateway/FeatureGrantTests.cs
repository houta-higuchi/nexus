using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using Yarp.ReverseProxy.Forwarder;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FeatureGrantTests
{
    private const string Roles = "/api/iam/roles";
    private const string Publish = "/authorization/v1/applications/IAM/modules/Directory/manifest";
    internal const string Manifest = """
        {
          "schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0","resources":[],
          "features":[{"code":"Team.View","name":"查看团队"},{"code":"Directory.View","name":"查看名录"}],
          "apis":[{"code":"IAM.Role.Get","operation":"IAM.Role.Get","name":"角色详情",
                   "routes":[{"method":"GET","path":"/api/iam/roles/{id}","parameterTypes":{"id":"uuid"}}],
                   "subjects":["user"],"mode":"feature","enabled":true,"uses":[],
                   "linkedFeatures":{"operator":"or","children":["Team.View","Directory.View"]}}]
        }
        """;

    public FeatureGrantTests()
    {
    }

    internal static async Task<(HttpClient, GatewayAuthorizationTests.Target)> StartAsync(
        AdminFixture fixture, TestEnvironment hosts, Action<IServiceCollection>? configureApi = null,
        string? gatewayCredential = null)
    {
        var credential = gatewayCredential ?? GatewayLogin.ConfigureCredential(fixture.Settings);
        await fixture.StartAsync(configureApi: configureApi);
        return await StartGatewayAsync(fixture, hosts, credential);
    }

    internal static async Task<(HttpClient, GatewayAuthorizationTests.Target)> StartGatewayAsync(
        AdminFixture fixture, TestEnvironment hosts, string credential)
    {
        using var auth = fixture.Auth();
        await fixture.LoginSessionAsync(auth, "reader");
        await hosts.StartRedisAsync();
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IAM:Api"] = "https://api.example.org/", ["IAM:GatewayCredential"] = credential
            }).Build();
        var target = new GatewayAuthorizationTests.Target(fixture);
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = fixture.IssuerHandler());
                s.AddSingleton<IForwarderHttpClientFactory>(target);
            }));
        await hosts.StartHostAsync(app);
        var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["IAM:Home"]!);
        gateway.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(gateway, auth, "iam-web"));
        gateway.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
        gateway.DefaultRequestHeaders.Add("Origin", gateway.BaseAddress.GetLeftPart(UriPartial.Authority));
        return (gateway, target);
    }

    private static async Task<string> RoleAsync(HttpClient admin, string name) =>
        Roles + "/" + (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(role => role.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();

    private static async Task GrantAsync(HttpClient admin, string path, params string[] features)
    {
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        var revision = state.GetProperty("revision").GetString();
        (await admin.PutAsJsonAsync(path, new { revision, features })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Api_catalog_lists_effective_feature_roles_and_enforces_six_declared_mode_ceilings()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Directory", "IAM");
        var manifest = JsonNode.Parse(Manifest)!;
        var entries = manifest["apis"]!.AsArray();
        var api = entries[0]!;
        api["group"] = "Directory";
        api["description"] = "角色标识";
        api["contractRef"] = "Role.Get";
        api["subjects"] = new JsonArray("user", "service");
        foreach (var mode in new[] { "public", "authenticated", "application", "service", "delegated" })
        {
            var subject = mode switch { "public" => "anonymous", "service" => "service", _ => "user" };
            entries.Add(new
            {
                code = mode, name = mode, operation = mode, mode, subjects = new[] { subject }, enabled = true,
                routes = new[] { new { method = "GET", path = "/api/iam/demo/" + mode } }, uses = Array.Empty<string>()
            });
        }
        (await publisher.PutAsJsonAsync(Publish, manifest)).EnsureSuccessStatusCode();
        var detail = await RoleAsync(admin, "Reader");
        await GrantAsync(admin, detail + "/features/IAM", "Directory.View");
        const string catalog = "/api/iam/applications/IAM/modules/Directory/manifest/apis";
        const string change = "/api/iam/applications/IAM/modules/Directory/manifest/overrides";
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(catalog)).StatusCode);
        var state = await admin.GetFromJsonAsync<JsonElement>(catalog);
        Assert.Equal("r1", state.GetProperty("revision").GetString());
        var items = state.GetProperty("apis").EnumerateArray().ToArray();
        Assert.Equal(6, items.Length);
        foreach (var entry in items)
        {
            var code = entry.GetProperty("code").GetString()!;
            var subjects = new[] { code == "public" ? "user" : "anonymous" };
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(change,
                new { revision = "r1", codes = new[] { code }, subjects })).StatusCode);
            if (code == "IAM.Role.Get") continue;
            Assert.Equal(HttpStatusCode.NotFound, (await gateway.GetAsync("/api/iam/demo/" + code)).StatusCode);
        }
        var shared = Assert.Single(items, item => item.TryGetProperty("group", out var group) && group.GetString() == "Directory");
        Assert.Equal("角色标识", shared.GetProperty("description").GetString());
        Assert.Equal("uuid", shared.GetProperty("routes")[0].GetProperty("parameterTypes").GetProperty("id").GetString());
        Assert.Equal("Reader", state.GetProperty("roles").GetProperty("IAM.Role.Get")[0].GetString());
        Assert.Equal("1.0.0", state.GetProperty("moduleVersion").GetString());
        var codes = new[] { "IAM.Role.Get" };
        foreach (var key in new[] { "mode", "requiredFeatures", "upstream" })
        {
            var invalid = JsonSerializer.SerializeToNode(new { revision = "r1", codes, disabled = false })!;
            invalid[key] = key == "mode" ? "public" : "https://elsewhere.invalid";
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(change, invalid)).StatusCode);
        }
        Assert.Equal(0, target.BusinessRequests);
        (await admin.PutAsJsonAsync(change, new { revision = "r1", codes, subjects = new[] { "service" } }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        var narrowed = await admin.GetFromJsonAsync<JsonElement>(catalog);
        Assert.Empty(narrowed.GetProperty("roles").GetProperty("IAM.Role.Get").EnumerateArray());
        Assert.Equal(0, target.BusinessRequests);
    }

    [Fact]
    public async Task Enabled_status_refreshes_hot_routes_and_restores_only_the_existing_feature_grants()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var direct = (await fixture.LoginAsync()).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Directory", "IAM");
        (await publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Manifest))).EnsureSuccessStatusCode();
        var detail = await RoleAsync(admin, "Reader");
        var features = detail + "/features/IAM";
        await GrantAsync(admin, features, "Team.View");
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(detail)).StatusCode);
        var warm = target.Directories;
        const string change = "/api/iam/applications/IAM/modules/Directory/manifest/overrides/IAM.Role.Get";
        (await admin.PutAsJsonAsync(change, new { revision = "r1", disabled = true })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(detail)).StatusCode);
        Assert.Equal(1, target.BusinessRequests);
        Assert.Equal(warm + 1, target.Directories);
        (await admin.PutAsJsonAsync(change, new { revision = "r2", disabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(detail)).StatusCode);
        Assert.Equal(warm + 2, target.Directories);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(detail)).StatusCode);
        await GrantAsync(admin, features);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        Assert.Equal(2, target.BusinessRequests);
    }

    [Fact]
    public async Task Shared_role_detail_requires_at_least_one_view_feature()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var direct = (await fixture.LoginAsync()).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Directory", "IAM");
        (await publisher.PutAsJsonAsync(Publish, JsonNode.Parse(Manifest))).EnsureSuccessStatusCode();
        var detail = await RoleAsync(admin, "Reader");
        var features = detail + "/features/IAM";
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        Assert.Equal(0, target.BusinessRequests);
        var catalog = await admin.GetFromJsonAsync<JsonElement>(features);
        var revision = catalog.GetProperty("revision").GetString();
        Assert.Equal("查看团队", catalog.GetProperty("available").GetProperty("Team.View").GetString());
        var entry = Assert.Single(catalog.GetProperty("apis").EnumerateArray());
        Assert.Equal("IAM.Role.Get", entry.GetProperty("code").GetString());
        Assert.Equal("or", entry.GetProperty("linkedFeatures").GetProperty("operator").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(features,
            new { revision, features = new[] { "IAM.Role.Get" } })).StatusCode);
        await GrantAsync(admin, features, "Team.View");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync(features,
            new { revision, features = Array.Empty<string>() })).StatusCode);
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var change = Assert.Single(audit!, item => item.GetProperty("action").GetString() == "RoleFeaturesChanged");
        Assert.Equal("Team.View", change.GetProperty("after").GetString());
        var scopes = await direct.GetFromJsonAsync<JsonElement>("/api/iam/role-scopes");
        Assert.Equal(JsonValueKind.Null, scopes.GetProperty("permissions").GetProperty("IAM:Team.View")[0].ValueKind);
        var role = await gateway.GetFromJsonAsync<JsonElement>(detail);
        Assert.Equal("Reader", role.GetProperty("name").GetString());
        Assert.False(role.TryGetProperty("permissions", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PutAsJsonAsync(detail, new { permissions = new[] { "IAM.Roles" } })).StatusCode);
        await GrantAsync(admin, features, "Directory.View");
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(detail)).StatusCode);
        await GrantAsync(admin, features);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(detail)).StatusCode);
        Assert.Equal(2, target.BusinessRequests);

        await GrantAsync(admin, features, "Team.View");
        var retired = JsonNode.Parse(Manifest)!;
        retired["moduleVersion"] = "2.0.0";
        retired["baseRevision"] = "r1";
        retired["apis"] = new JsonArray();
        retired["features"] = new JsonArray();
        (await publisher.PutAsJsonAsync(Publish, retired)).EnsureSuccessStatusCode();
        var remaining = await direct.GetFromJsonAsync<JsonElement>("/api/iam/role-scopes");
        Assert.False(remaining.GetProperty("permissions").TryGetProperty("IAM:Team.View", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
    }

    [Fact]
    public async Task Assignment_retains_both_contract_permissions_and_the_published_requirements()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var direct = (await fixture.LoginAsync()).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Directory", "IAM");
        const string users = "/api/iam/users";
        var reader = (await admin.GetFromJsonAsync<JsonElement>(users + "?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var path = $"{users}/{reader}/roles";
        foreach (var permission in new[] { "IAM.Users", "IAM.Roles" })
            (await admin.PostAsJsonAsync(Roles, new { name = permission, permissions = new[] { permission } }))
                .EnsureSuccessStatusCode();
        async Task SetAsync(string name, bool enabled)
        {
            var permissions = enabled ? new[] { name } : [];
            (await admin.PutAsJsonAsync(await RoleAsync(admin, name), new { permissions })).EnsureSuccessStatusCode();
        }
        var both = new { roles = new[] { "Reader", "IAM.Roles", "IAM.Users" } };
        (await admin.PutAsJsonAsync(path, both)).EnsureSuccessStatusCode();
        async Task AssignAsync(HttpStatusCode expected)
        {
            Assert.Equal(expected, (await gateway.PutAsJsonAsync(path, both)).StatusCode);
            Assert.Equal(expected, (await direct.PutAsJsonAsync(path, both)).StatusCode);
        }
        await AssignAsync(HttpStatusCode.NoContent);
        foreach (var name in new[] { "IAM.Users", "IAM.Roles" })
        {
            await SetAsync(name, false);
            await AssignAsync(HttpStatusCode.Forbidden);
            await SetAsync(name, true);
        }
        Assert.Equal(1, target.BusinessRequests);

        var manifest = JsonNode.Parse(Manifest)!;
        manifest["features"]!.AsArray().Add(new { code = "Assign", name = "角色分配" });
        manifest["features"]!.AsArray().Add(new { code = "Review", name = "授权复核" });
        manifest["apis"]!.AsArray().Add(JsonNode.Parse("""
            {"code":"IAM.User.AssignRoles","operation":"IAM.User.AssignRoles","name":"分配用户角色",
             "routes":[{"method":"PUT","path":"/api/iam/users/{id}/roles","parameterTypes":{"id":"uuid"}}],
             "subjects":["user"],"mode":"feature","enabled":true,"uses":[],
             "linkedFeatures":{"operator":"and","children":["Assign",
                {"operator":"or","children":["Team.View","Directory.View"]}]},
             "requiredFeatures":"Review"}
            """));
        (await publisher.PutAsJsonAsync(Publish, manifest)).EnsureSuccessStatusCode();
        await AssignAsync(HttpStatusCode.Forbidden);
        var features = await RoleAsync(admin, "Reader") + "/features/IAM";
        await GrantAsync(admin, features, "Assign", "Review");
        await AssignAsync(HttpStatusCode.Forbidden);
        await GrantAsync(admin, features, "Assign", "Team.View");
        await AssignAsync(HttpStatusCode.Forbidden);
        await GrantAsync(admin, features, "Assign", "Directory.View", "Review");
        await AssignAsync(HttpStatusCode.NoContent);
        Assert.Equal(2, target.BusinessRequests);

        const string change = "/api/iam/applications/IAM/modules/Directory/manifest/overrides/IAM.User.AssignRoles";
        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync(change,
            new { revision = "r1", disabled = false, linkedFeatures = "Unknown" })).StatusCode);
        (await admin.PutAsJsonAsync(change, new { revision = "r1", disabled = false, linkedFeatures = "Team.View" }))
            .EnsureSuccessStatusCode();
        var state = await admin.GetFromJsonAsync<JsonElement>(features);
        var entry = Assert.Single(state.GetProperty("apis").EnumerateArray(),
            api => api.GetProperty("code").GetString() == "IAM.User.AssignRoles");
        Assert.Equal("Team.View", entry.GetProperty("linkedFeatures").GetString());
        Assert.Equal("Review", entry.GetProperty("requiredFeatures").GetString());
        Assert.Equal(["IAM.Users", "IAM.Roles"], entry.GetProperty("permissions").Deserialize<string[]>()!);
        await AssignAsync(HttpStatusCode.Forbidden);
        await GrantAsync(admin, features, "Team.View");
        await AssignAsync(HttpStatusCode.Forbidden);
        await GrantAsync(admin, features, "Team.View", "Review");
        await AssignAsync(HttpStatusCode.NoContent);
        await SetAsync("IAM.Roles", false);
        await AssignAsync(HttpStatusCode.Forbidden);
        Assert.Equal(3, target.BusinessRequests);
    }
}
