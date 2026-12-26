using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexus.HttpClients.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class RetrievalScopeTests
{
    private const string Route = "/api/iam/products/retrieval";
    private const string Scope = "Browse/IAM.Product.Retrieve/Product/Read/Retrieval";

    public RetrievalScopeTests()
    {
    }

    [Fact]
    public async Task Highest_similarity_does_not_displace_authorized_documents_and_ids_only_narrow_the_scope()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await BuildIndexAsync(shop);
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(Route)).StatusCode);
        await shop.GrantAsync("主管", new() { [Scope] = "organization" }, "Browse");

        // B has the highest similarity. A is visible but its cost is hidden.
        await ExpectAsync(shop.Gateway, Route, ["A", "D"], ["说明 A", "说明 D"]);
        await ExpectAsync(shop.Gateway, Route + "?ids=B&ids=D&ids=D", ["D"], ["说明 D"]);
        await ExpectAsync(shop.Gateway, Route + "?ids=B", [], []);
    }

    [Fact]
    public async Task Warm_fragments_follow_the_current_user_project_membership_and_field_grants()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await BuildIndexAsync(shop);
        var gateway = shop.Gateway;
        var reader = gateway.DefaultRequestHeaders.GetValues("Cookie").Single();
        gateway.DefaultRequestHeaders.Remove("Cookie");
        var analyst = await shop.AnalystTicketAsync();
        var path = shop.Features("分析员");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [Scope] = "all" },
            reads = new Dictionary<string, string> { [Scope + "/costAmount"] = "plain" }
        })).EnsureSuccessStatusCode();
        gateway.DefaultRequestHeaders.Add("Cookie", analyst);
        await ExpectAsync(gateway, Route, ["B", "A"], ["说明 B 成本 4200", "说明 A 成本 3000"]);
        var hits = shop.CardCacheHits;
        await ExpectAsync(gateway, Route, ["B", "A"], ["说明 B 成本 4200", "说明 A 成本 3000"]);
        Assert.True(shop.CardCacheHits > hits);

        gateway.DefaultRequestHeaders.Remove("Cookie");
        gateway.DefaultRequestHeaders.Add("Cookie", reader);
        await GrantProjectAsync(shop);
        await shop.ChangeProjectsAsync("生产一");
        await ExpectAsync(gateway, Route, ["A"], ["说明 A"]);
        hits = shop.CardCacheHits;
        await ExpectAsync(gateway, Route, ["A"], ["说明 A"]);
        Assert.True(shop.CardCacheHits > hits);
        await shop.ChangeProjectsAsync(null);
        await ExpectAsync(gateway, Route, [], []);

        gateway.DefaultRequestHeaders.Remove("Cookie");
        gateway.DefaultRequestHeaders.Add("Cookie", analyst);
        await shop.GrantAsync("分析员", new() { [Scope] = "all" }, "Browse");
        await ExpectAsync(gateway, Route, ["B", "A"], ["说明 B", "说明 A"]);
    }

    [Fact]
    public async Task An_authorized_indexer_cannot_answer_for_a_user_or_bypass_an_unavailable_membership_provider()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        await GrantProjectAsync(shop);
        await shop.ChangeProjectsAsync("生产一");
        await ExpectAsync(shop.Gateway, Route, [], []);
        await BuildIndexAsync(shop);
        await ExpectAsync(shop.Gateway, Route, ["A"], ["说明 A"]);
        await ExpectAsync(shop.Gateway, Route + "?ids=B", [], []);

        shop.StopMembershipProvider();
        using var denied = await shop.Gateway.GetAsync(Route);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        var error = await denied.Content.ReadAsStringAsync();
        Assert.DoesNotContain("说明", error);
        Assert.DoesNotContain("modelInput", error);
    }

    private static async Task BuildIndexAsync(ProductFixture shop)
    {
        var authority = shop.Authority;
        var credential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        const string prefix = "Authorization:MachineExecutors:indexer:";
        authority.Settings[prefix + "Application"] = "IAM";
        authority.Settings[prefix + "Stage"] = "service";
        authority.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential)));

        using var publisher = ManifestTests.Publisher(authority, "index", "Index", "IAM");
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"r1","resources":[],
             "features":[{"code":"Index.Build","name":"合成索引"}],
             "apis":[{"code":"Index.Start","name":"建立索引","operation":"Index.Start","mode":"service",
               "subjects":["service"],"enabled":true,"uses":[],"linkedFeatures":"Index.Build",
               "routes":[{"method":"POST","path":"/api/iam/index"}]}]}
            """);
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Index/manifest", manifest))
            .EnsureSuccessStatusCode();
        var admin = shop.Admin;
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name = "索引", permissions = new[] { "IAM.Access" } }))
            .EnsureSuccessStatusCode();
        var role = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "索引").GetProperty("id").GetGuid();
        await PermitAsync(admin, role, "IAM", "Index.Build");
        var secret = await SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "合成索引", clientId = "indexer", kind = "service", application = "IAM", enabled = true,
            roleIds = new[] { role }
        }));
        using var auth = authority.Auth();
        var token = await AccessTokenAsync(auth, "indexer", secret, "IAM");
        using var iam = authority.Api();
        iam.BaseAddress = new Uri("https://iam.example.org/");
        Assert.Equal(401, await shop.Index.BuildAsync(iam, credential, "", default));
        Assert.Empty(shop.Index.DocumentIds);
        Assert.Equal(200, await shop.Index.BuildAsync(iam, credential, token, default));
        Assert.Equal(403, await MachineAuthorization.AuthorizeAsync(iam, credential, token, "IAM",
            "IAM.Product.Retrieve", "IAM.Product.Retrieve", "r2", default));
    }

    private static async Task GrantProjectAsync(ProductFixture shop)
    {
        var path = shop.Features("主管");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        var condition = new { type = "and", children = new[] { new { type = "relation", name = "projectMember" } } };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Browse" }, policy = new { name = "参与", version = 0, condition },
            scopes = new Dictionary<string, string> { [Scope] = "policy:参与" }
        })).EnsureSuccessStatusCode();
    }

    private static async Task ExpectAsync(HttpClient gateway, string path, string[] ids, string[] fragments)
    {
        var reply = await gateway.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal(ids, reply.GetProperty("candidates").Deserialize<string[]>());
        Assert.Equal(fragments, reply.GetProperty("rerankInput").Deserialize<string[]>());
        Assert.Equal(fragments.Reverse(), reply.GetProperty("modelInput").Deserialize<string[]>());
        Assert.Equal(string.Join("；", fragments.Reverse()), reply.GetProperty("answer").GetString());
        Assert.Equal(ids.Reverse(), reply.GetProperty("citations").Deserialize<string[]>());
    }
}
