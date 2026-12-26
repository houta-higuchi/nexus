using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Gateway;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Iam.Roles;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Roles;

public sealed class PrivilegeEscalationTests
{
    private const string Roles = "/api/iam/roles";

    public PrivilegeEscalationTests()
    {
    }

    [Fact]
    public async Task Role_editor_cannot_add_permissions_to_own_role_but_another_admin_can()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Roles");
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var editor = (await fixture.LoginAsync()).Api;
        async Task<JsonElement> ReaderAsync() => (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(row => row.GetProperty("name").GetString() == "Reader");
        var role = await ReaderAsync();
        var path = $"{Roles}/{role.GetProperty("id").GetGuid()}";
        var input = new { permissions = new[] { "IAM.Access", "IAM.Roles", "IAM.Users" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PutAsJsonAsync(path, input)).StatusCode);
        Assert.Equal(role.GetRawText(), (await ReaderAsync()).GetRawText());
        var audit = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!;
        Assert.Contains(audit, row => row.GetProperty("action").GetString() == "DelegationDenied");
        (await admin.PutAsJsonAsync(path, input)).EnsureSuccessStatusCode();
        (await editor.GetAsync("/api/iam/users")).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Cross_configuration_edits_cannot_expand_a_scoped_managers_product_visibility()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        var admin = shop.Admin;
        var manager = shop.Gateway;
        const string products = "/api/iam/products";
        const string orgs = "/api/iam/organizations";
        const string ceiling = "/api/iam/applications/IAM/modules/Goods/mandatory-policies/Product";
        const string key = "Browse/IAM.Product.List/Product/Read/List";
        using var security = await shop.PolicyOperatorAsync();
        var reader = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var member = $"{orgs}/members/{reader}";
        (await admin.PutAsJsonAsync($"/api/iam/users/{reader}/roles",
            new { roles = new[] { "Reader", "强制策略管理" } })).EnsureSuccessStatusCode();
        (await admin.PostAsJsonAsync(Roles, new { name = "其他岗位", permissions = Array.Empty<string>() }))
            .EnsureSuccessStatusCode();
        var roles = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!;
        Guid Id(string name) => roles.Single(x => x.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"{Roles}/{Id("Reader")}", new
        {
            permissions = new[] { "IAM.Access", "IAM.Roles", "IAM.Users", "IAM.Organizations" }
        })).EnsureSuccessStatusCode();
        var other = $"{Roles}/{Id("其他岗位")}/features/IAM";
        var own = shop.Features("主管");
        async Task<string> RevisionAsync(string path) =>
            (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString()!;
        static object Grant(string revision, int version, string field, string binding) => new
        {
            revision, features = new[] { "Browse" }, scopes = new Dictionary<string, string> { [key] = "policy:范围" },
            policy = new { name = "范围", version, condition = new { type = "and", children = new[] {
                new { type = "comparison", field, @operator = "eq", binding } } } }
        };
        (await admin.PutAsJsonAsync(own, Grant(await RevisionAsync(own), 0, "owner", "currentUser")))
            .EnsureSuccessStatusCode();
        var limit = new { version = 0, executor = "Clearance", companyId = shop.First, maximumLevel = 1 };
        (await security.PutAsJsonAsync(ceiling, limit)).EnsureSuccessStatusCode();
        async Task<string[]> ItemsAsync() => (await manager.GetFromJsonAsync<JsonElement>(products))
            .GetProperty("items").Deserialize<string[]>()!;
        Assert.Equal(["D"], await ItemsAsync());

        var revision = await RevisionAsync(other);
        var shared = Grant(revision, 1, "organization", "assignment");
        var ownRevision = await RevisionAsync(own);
        var change = new { revision = ownRevision, features = new[] { "Browse" },
            scopes = new Dictionary<string, string> { [key] = "all" } };
        var relaxed = limit with { version = 1, maximumLevel = 3 };
        var move = new { parentId = shop.First, version = 1 };
        (await admin.PostAsJsonAsync(orgs + "/positions", new { organizationId = shop.First, name = "高权岗位",
            roleIds = new[] { Id("主管") } })).EnsureSuccessStatusCode();
        var post = (await admin.GetFromJsonAsync<JsonElement>(orgs + "/positions")).GetProperty("items")[0].GetProperty("id").GetGuid();
        var membership = new { organizationIds = new[] { shop.First, shop.Second }, primaryId = shop.First, version = 1 };
        using var direct = await shop.ReplicaAsync();
        var responses = new[]
        {
            await manager.PutAsJsonAsync(member + "/transfer", new { membership, positionIds = new[] { post } }),
            await direct.PutAsJsonAsync(member, membership with { primaryId = shop.Second }),
            await manager.PutAsJsonAsync($"{orgs}/{shop.Second}/parent", move),
            await direct.PutAsJsonAsync(other, shared),
            await manager.PutAsJsonAsync(own, change),
            await direct.PutAsJsonAsync(ceiling, relaxed)
        };
        Assert.Equal(Enumerable.Repeat(HttpStatusCode.Forbidden, responses.Length), responses.Select(r => r.StatusCode));
        Assert.Equal(revision, await RevisionAsync(other));
        Assert.Equal(ownRevision, await RevisionAsync(own));
        Assert.Equal(1, (await admin.GetFromJsonAsync<JsonElement>(member)).GetProperty("version").GetInt32());
        Assert.Equal(["D"], await ItemsAsync());
        (await admin.PutAsJsonAsync(other, shared)).EnsureSuccessStatusCode();
        (await security.PutAsJsonAsync(ceiling, relaxed)).EnsureSuccessStatusCode();
        Assert.Equal(["A", "D"], await ItemsAsync());
        (await admin.PutAsJsonAsync($"{orgs}/{shop.Second}/parent", move)).EnsureSuccessStatusCode();

        // An independent editor needs authority over every role referencing the shared policy.
        var operatorId = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=policy-operator"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"{Roles}/{Id("强制策略管理")}", new
        {
            permissions = new[] { "IAM.Access", "IAM.Roles", "IAM.MandatoryPolicies" }
        })).EnsureSuccessStatusCode();
        var policy = Assert.Single(((await admin.GetFromJsonAsync<JsonElement>("/api/iam/delegations/policies")).GetProperty("items").Deserialize<DelegationPolicyDto[]>(JsonSerializerOptions.Web))!);
        async Task DelegateAsync(int version, params Guid[] roleIds) =>
            (await admin.PutAsJsonAsync($"/api/iam/delegations/{operatorId}",
                new SetDelegationInput([], [], roleIds, [], ["IAM"], [policy.Id], null, null, version)))
                .EnsureSuccessStatusCode();
        await DelegateAsync(0, Id("其他岗位"));
        var restrict = Grant(await RevisionAsync(other), 2, "owner", "currentUser");
        Assert.Equal(HttpStatusCode.Forbidden, (await security.PutAsJsonAsync(other, restrict)).StatusCode);
        Assert.Equal(["A", "D"], await ItemsAsync());
        await DelegateAsync(1, Id("其他岗位"), Id("主管"));
        (await security.PutAsJsonAsync(other, restrict)).EnsureSuccessStatusCode();
        Assert.Equal(["D"], await ItemsAsync());
    }

    [Fact]
    public async Task Catalog_changes_check_the_complete_batch_and_recheck_each_step_before_enabling()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, _) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        await fixture.GrantAsync("IAM.Applications", "IAM.Roles");
        using var editor = (await fixture.LoginAsync()).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Directory", "IAM");
        var manifest = JsonNode.Parse(FeatureGrantTests.Manifest)!;
        var apis = manifest["apis"]!.AsArray();
        apis[0]!["linkedFeatures"] = "Team.View";
        var second = apis[0]!.DeepClone();
        second["code"] = "Team.Get";
        second["operation"] = "Team.Get";
        second["requiredFeatures"] = "Team.View";
        second["routes"]![0]!["path"] = "/team/{id}";
        apis.Add(second);
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Directory/manifest", manifest))
            .EnsureSuccessStatusCode();
        var reader = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(row => row.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        var detail = $"{Roles}/{reader}";
        var path = detail + "/features/IAM";
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        var grant = new { revision = state.GetProperty("revision").GetString(), features = new[] { "Directory.View" } };
        (await admin.PutAsJsonAsync(path, grant)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        const string catalog = "/api/iam/applications/IAM/modules/Directory/manifest";
        const string batch = catalog + "/overrides";
        const string single = batch + "/IAM.Role.Get";
        var codes = new[] { "Team.Get", "IAM.Role.Get" };
        var proposal = new { revision = "r1", codes, linkedFeatures = "Directory.View" };
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PutAsJsonAsync(batch, proposal)).StatusCode);
        var original = await admin.GetFromJsonAsync<JsonElement>(catalog);
        Assert.Equal("r1", original.GetProperty("revision").GetString());
        Assert.Empty(original.GetProperty("overrides").EnumerateObject());
        (await editor.PutAsJsonAsync(single, new { revision = "r1", disabled = true, proposal.linkedFeatures }))
            .EnsureSuccessStatusCode();
        var enable = new { revision = "r2", disabled = false };
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PutAsJsonAsync(single, enable)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(detail)).StatusCode);
        (await admin.PutAsJsonAsync(single, enable)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(detail)).StatusCode);

        var user = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"/api/iam/delegations/{user}",
            new SetDelegationInput([], [], [], [], ["IAM"], [], null, null, 0))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.PutAsJsonAsync(single,
            new { revision = "r3", disabled = true })).StatusCode);
        Assert.Equal("r3", (await admin.GetFromJsonAsync<JsonElement>(catalog)).GetProperty("revision").GetString());
        var denials = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!;
        Assert.Contains(denials, item => item.GetProperty("action").GetString() == "DelegationDenied" &&
            item.GetProperty("actorId").GetGuid() == user);
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("/api/iam/audit")).StatusCode);
    }
}
