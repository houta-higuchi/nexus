using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class PolicyConformanceTests
{
    private const string Api = "IAM.Product.Cards";
    private const string Cards = "/api/iam/products/cards";
    private const string Scope = "Browse/IAM.Product.Cards/Product/Read/List";

    public PolicyConformanceTests()
    {
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Public_service_plan_matches_scoped_cards_and_fails_closed_on_unsupported_constraints(bool readOnlyCards)
    {
        await using var shop = new ProductFixture();
        var iam = shop.Authority;
        var gateway = GatewayLogin.ConfigureCredential(iam.Settings);
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        const string prefix = "Authorization:MachineExecutors:goods:";
        iam.Settings[prefix + "Application"] = "IAM";
        iam.Settings[prefix + "Stage"] = "service";
        iam.Settings[prefix + "UserHttp"] = "true";
        iam.Settings[prefix + "ReadApi"] = Api;
        iam.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        await shop.StartAsync(gateway, readOnlyCards: readOnlyCards);
        var path = shop.Features("主管");
        var state = await shop.Admin.GetFromJsonAsync<JsonElement>(path);
        var condition = JsonNode.Parse("""
            {"type":"or","children":[
                {"type":"comparison","field":"owner","operator":"eq","binding":"currentUser"},
                {"type":"relation","name":"projectMember"}
            ]}
            """);
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision = state.GetProperty("revision"), features = new[] { "Browse" },
            policy = new { name = "参与", version = 0, condition },
            scopes = new Dictionary<string, string> { [Scope] = "policy:参与" },
            reads = new Dictionary<string, string> { [Scope + "/customerPhone"] = "masked" }
        })).EnsureSuccessStatusCode();
        await shop.ChangeProjectsAsync("生产一");

        using var protocol = iam.Api();
        protocol.DefaultRequestHeaders.Authorization = new("Bearer", gateway);
        var catalog = await protocol.GetFromJsonAsync<JsonElement>("/authorization/v1/applications/IAM/routes");
        var revision = catalog.GetProperty("revision").GetString();
        using var session = (await iam.LoginAsync()).Api;
        var proof = session.DefaultRequestHeaders.Authorization!.Parameter;
        protocol.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", proof);
        const string endpoint = "/authorization/v1/decisions";
        var request = new
        {
            schemaVersion = "1.0", application = "IAM", stage = "service", api = Api, operation = Api, revision, mode = "user",
            capabilities = new[] { "comparison", "and", "or", "relation:projectMember", "mask:Phone" }
        };
        var preflight = await protocol.PostAsJsonAsync(endpoint, request with { stage = "gateway", capabilities = Array.Empty<string>() });
        preflight.EnsureSuccessStatusCode();
        Assert.Empty((await preflight.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("plans").EnumerateArray());
        protocol.DefaultRequestHeaders.Authorization = new("Bearer", key);
        if (!readOnlyCards)
        {
            await DeniedAsync(request, HttpStatusCode.Forbidden, "Operation");
            var local = await shop.Gateway.GetFromJsonAsync<JsonElement>(Cards);
            Assert.Equal(2, local.GetProperty("total").GetInt32());
            Assert.Empty(local.GetProperty("costQueries").EnumerateArray());
            Assert.Equal(HttpStatusCode.Forbidden,
                (await shop.Gateway.GetAsync(Cards + "?aggregate=costAmount")).StatusCode);
            return;
        }
        var response = await protocol.PostAsJsonAsync(endpoint, request);
        response.EnsureSuccessStatusCode();
        var sample = new JsonObject
        {
            ["manifest"] = shop.ManifestSample,
            ["request"] = JsonSerializer.SerializeToNode(request),
            ["decision"] = await response.Content.ReadFromJsonAsync<JsonNode>(),
            ["rows"] = JsonSerializer.SerializeToNode(shop.Seeded.Where(p => p.TenantId == null).ToDictionary(
                p => p.Name, p => new { name = p.Name, owner = p.OwnerId, organizationId = p.OrganizationId,
                    projectId = p.ProjectId, customerPhone = p.CustomerPhone, costAmount = p.CostAmount })),
            ["projects"] = JsonSerializer.SerializeToNode(new[] { shop.Seeded.Single(p => p.Name == "A").ProjectId })
        };
        var visible = PolicyReader.Read(sample);
        Assert.Equal(["A", "D"], visible.Select(pair => pair.Key));
        Assert.Equal("138****5678", visible["A"]!["customerPhone"]!.GetValue<string>());
        var page = await shop.Gateway.GetFromJsonAsync<JsonObject>(Cards);
        Assert.Equal(visible.Count, page!["total"]!.GetValue<int>());
        Assert.Equal(["A", "D"], page["items"]!.AsArray().Select(item => item!["name"]!.ToString()));
        foreach (var item in page["items"]!.AsArray())
        {
            item!.AsObject().Remove("allowedActions");
            Assert.True(JsonNode.DeepEquals(visible[item["name"]!.ToString()], item), item.ToJsonString());
        }

        async Task DeniedAsync(object body, HttpStatusCode status, string code)
        {
            using var denied = await protocol.PostAsJsonAsync(endpoint, body);
            Assert.Equal(status, denied.StatusCode);
            var failure = await denied.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(code, failure.GetProperty("code").GetString());
            Assert.False(failure.TryGetProperty("plans", out _));
        }
        foreach (var missing in request.capabilities)
            await DeniedAsync(request with { capabilities = request.capabilities.Except([missing]).ToArray() },
                HttpStatusCode.Forbidden, "Operation");
        await DeniedAsync(request with { api = "IAM.Product.List", operation = "IAM.Product.List" }, HttpStatusCode.Forbidden, "Operation");
        await DeniedAsync(request with { stage = "gateway" }, HttpStatusCode.Forbidden, "Operation");
        await DeniedAsync(request with { operation = "IAM.Product.List" }, HttpStatusCode.Forbidden, "Operation");
        await DeniedAsync(request with { capabilities = new[] { "comparison", "comparison" } }, HttpStatusCode.BadRequest, "Request");
        await DeniedAsync(request with { revision = "stale" }, HttpStatusCode.Conflict, "Revision");
        protocol.DefaultRequestHeaders.Remove("X-Nexus-Subject-Proof");
        await DeniedAsync(request, HttpStatusCode.Unauthorized, "Subject");
        protocol.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", proof);

        using var admin = await shop.PolicyOperatorAsync();
        (await admin.PutAsJsonAsync("/api/iam/applications/IAM/modules/Goods/mandatory-policies/Product",
            new { version = 0, executor = "Clearance", companyId = shop.First, maximumLevel = 1 })).EnsureSuccessStatusCode();
        await DeniedAsync(request, HttpStatusCode.Forbidden, "Operation");
        var restricted = await shop.Gateway.GetFromJsonAsync<JsonObject>(Cards);
        Assert.Equal("D", Assert.Single(restricted!["items"]!.AsArray())!["name"]!.ToString());
        await shop.GrantAsync("主管", [], []);
        await DeniedAsync(request, HttpStatusCode.Forbidden, "Operation");
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(Cards)).StatusCode);
    }
}
