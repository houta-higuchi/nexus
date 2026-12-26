using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Explanations;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class PermissionExplanationTests
{
    private const string Endpoint = "/authorization/v1/explanations";
    private const string Cards = "Browse/IAM.Product.Cards/Product/Read/List";
    private const string Edit = "Browse/IAM.Product.Edit/Product/Edit/Load";
    private const string Visibility = "Browse/IAM.Product.Edit/Product/Read/Visibility";

    public PermissionExplanationTests()
    {
    }

    private static async Task<Guid> ReaderAsync(ProductFixture shop) =>
        (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();

    private static async Task<HttpClient> AnalystAsync(ProductFixture shop)
    {
        const string role = "权限分析员";
        var permissions = new[] { "IAM.Access", "IAM.Users", "IAM.Roles", "IAM.Audit" };
        var password = "New!" + Guid.NewGuid();
        var admin = shop.Admin;
        (await admin.PostAsJsonAsync("/api/iam/users", new { userName = "expert", name = role, password })).EnsureSuccessStatusCode();
        var id = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=expert"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PostAsJsonAsync("/api/iam/roles", new { name = role, permissions })).EnsureSuccessStatusCode();
        var roleId = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == role).GetProperty("id").GetGuid();
        var path = $"/api/iam/roles/{roleId}/features/IAM";
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        var scopes = new Dictionary<string, string> { [Cards] = "all" };
        (await admin.PutAsJsonAsync(path, new { revision, features = new[] { "Browse" }, scopes })).EnsureSuccessStatusCode();
        (await admin.PutAsJsonAsync($"/api/iam/users/{id}/roles", new { roles = new[] { role } })).EnsureSuccessStatusCode();
        return await shop.LoginAsync("expert", password);
    }

    private static Task<HttpResponseMessage> CommitAsync(HttpClient client, CommitSimulationInput input) =>
        client.PostAsJsonAsync("/api/iam/simulations/commit", input);

    private static async Task<SimulationDto> ReadSimulationAsync(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        Assert.DoesNotContain("projectMember", await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<SimulationDto>())!;
    }

    [Fact]
    public async Task Simulation_compares_one_shared_policy_for_both_assignments_without_changing_live_access()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        using var analyst = await AnalystAsync(shop);
        var subject = await ReaderAsync(shop);
        var path = shop.Features("主管");
        var role = Guid.Parse(path.Split('/')[4]);
        var scopes = new Dictionary<string, string> { [Cards] = "policy:负责商品" };
        var features = new[] { "Browse" };
        async Task<string> RevisionAsync() =>
            (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString()!;
        async Task<string[]> CardsAsync() =>
            (await shop.Gateway.GetFromJsonAsync<JsonElement>("/api/iam/products/cards")).GetProperty("items")
                .EnumerateArray().Select(i => i.GetProperty("name").GetString()!).ToArray();
        var owner = new { type = "comparison", field = "owner", @operator = "eq", binding = "currentUser" };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision = await RevisionAsync(), features, scopes,
            policy = new { name = "负责商品", version = 0, condition = new { type = "and", children = new[] { owner } } }
        })).EnsureSuccessStatusCode();
        await shop.GrantAsync("员工", scopes, "Browse");
        await shop.ChangeProjectsAsync("生产一");
        Assert.Equal(["C", "D"], await CardsAsync());
        var revision = await RevisionAsync();
        var condition = new { type = "and", children = new[] { new { type = "relation", name = "projectMember" } } };
        var change = new { revision, features, scopes, policy = new { name = "负责商品", version = 1, condition } };
        const string code = "IAM.Product.Cards";
        var samples = new[] { "A", "B", "C", "D" }.Select(record =>
            new ExplainPermissionInput(subject, "IAM", code, code, null, "Product", record))
            .Append(new ExplainPermissionInput(subject, "IAM", "Unknown", "Unknown", null, "Product", "A")).ToArray();
        var request = new { role, application = "IAM", change, samples };
        var response = await analyst.PostAsJsonAsync("/authorization/v1/simulations", request);
        var result = await ReadSimulationAsync(response);
        Assert.Equal(["主管", "员工"], result.Roles.Select(r => r.Name).Order(StringComparer.Ordinal));
        Assert.All(result.Members, member => Assert.Equal(subject, member.Subject));
        Assert.Equal(new[] { shop.First, shop.Second }.Order(), result.Members.Select(m => m.Organization!.Value).Order());
        Assert.Equal(["added", "added", "removed", "removed", "indeterminate"], result.Records.Select(r => r.Change));
        Assert.Contains(result.Records[1].After.Reasons, reason => reason.Assignment == "员工");
        Assert.Equal(revision, await RevisionAsync());
        Assert.Equal(["C", "D"], await CardsAsync());

        var input = JsonSerializer.SerializeToElement(request, JsonSerializerOptions.Web)
            .Deserialize<SimulationInput>(JsonSerializerOptions.Web)!;
        var stale = new CommitSimulationInput(input, result.Baseline);
        // A concurrent editor changed a different role referencing the same policy.
        await shop.GrantAsync("员工", scopes, "Browse", "Inspect");
        Assert.Equal(revision, await RevisionAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await CommitAsync(analyst, stale)).StatusCode);
        Assert.Equal(["C", "D"], await CardsAsync());

        var refreshed = await ReadSimulationAsync(await analyst.PostAsJsonAsync("/api/iam/simulations", input));
        Assert.NotEqual(result.Baseline, refreshed.Baseline);
        var approved = new CommitSimulationInput(input, refreshed.Baseline);
        (await CommitAsync(analyst, approved)).EnsureSuccessStatusCode();
        Assert.Equal(["A", "B"], await CardsAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await CommitAsync(analyst, approved)).StatusCode);
        var live = (await (await analyst.PostAsJsonAsync(Endpoint, samples[0])).Content.ReadFromJsonAsync<ExplanationDto>())!;
        Assert.Equal(refreshed.Records[0].After.Outcome, live.Outcome);
        Assert.Equal(refreshed.Records[0].After.Revision, live.Revision);

        var manager = (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=expert"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var policyId = (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/delegations/policies")).GetProperty("items").EnumerateArray().ToArray()
            .Single().GetProperty("id").GetGuid();
        var scope = new SetDelegationInput([subject], [shop.First], [role], [], ["IAM"], [policyId], null, null, 0);
        (await shop.Admin.PutAsJsonAsync($"/api/iam/delegations/{manager}", scope)).EnsureSuccessStatusCode();
        var forbidden = await analyst.PostAsJsonAsync("/api/iam/simulations", request);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.DoesNotContain("员工", await forbidden.Content.ReadAsStringAsync());
        var onlyRole = new { revision = await RevisionAsync(), features, scopes };
        var hidden = new ExplainPermissionInput(subject, "IAM", code, code, shop.First, "Product", "B");
        var missing = await analyst.PostAsJsonAsync("/api/iam/simulations", new
            { role, application = "IAM", change = onlyRole, samples = new[] { hidden } });
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(string.Empty, await missing.Content.ReadAsStringAsync());
        Assert.Equal(["A", "B"], await CardsAsync());
    }

    [Fact]
    public async Task Explanations_match_gateway_fields_and_edit_without_issuing_authority()
    {
        await using var shop = new ProductFixture();
        await shop.StartAsync();
        using var analyst = await AnalystAsync(shop);
        var subject = await ReaderAsync(shop);
        var path = shop.Features("主管");
        var revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        var scopes = new Dictionary<string, string> { [Cards] = "organization", [Edit] = "self", [Visibility] = "organization" };
        var reads = new Dictionary<string, string> { [Cards + "/costAmount"] = "plain", [Cards + "/customerPhone"] = "masked" };
        (await shop.Admin.PutAsJsonAsync(path, new { revision, features = new[] { "Browse" }, scopes, reads })).EnsureSuccessStatusCode();
        var next = (await shop.Admin.GetFromJsonAsync<RoleFeaturesDto>(path))!;
        var candidate = new
        {
            role = Guid.Parse(path.Split('/')[4]), application = "IAM",
            change = new { revision = next.Revision, features = next.Features, scopes, reads,
                queries = new[] { Cards + "/costAmount/filter" } },
            samples = new[] { new ExplainPermissionInput(subject, "IAM", "IAM.Product.Cards", "IAM.Product.Cards", null, "Product", "A") }
        };
        var simulated = await ReadSimulationAsync(await analyst.PostAsJsonAsync("/api/iam/simulations", candidate));
        var preview = Assert.Single(simulated.Records);
        Assert.Equal("changed", preview.Change);
        Assert.Empty(preview.Before.QueryFields);
        Assert.Equal(["filter"], preview.After.QueryFields["costAmount"]);
        const string filtered = "/api/iam/products/cards?minCost=1000";
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync(filtered)).StatusCode);
        (await analyst.PostAsJsonAsync("/api/iam/simulations/commit",
            new { simulation = candidate, baseline = simulated.Baseline })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await shop.Gateway.GetAsync(filtered)).StatusCode);
        await shop.GrantAsync("员工", new() { [Cards] = "organization" }, "Browse");
        var items = (await shop.Gateway.GetFromJsonAsync<JsonElement>("/api/iam/products/cards")).GetProperty("items");
        Assert.Equal("138****5678", items[0].GetProperty("customerPhone").GetString());
        Assert.Equal(3000m, items[0].GetProperty("costAmount").GetDecimal());
        Assert.False(items[1].TryGetProperty("costAmount", out _));
        async Task<JsonElement> ExplainAsync(string record, string operation, Guid? organization = null)
        {
            var response = await analyst.PostAsJsonAsync(Endpoint,
                new ExplainPermissionInput(subject, "IAM", operation, operation, organization, "Product", record));
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<JsonElement>();
        }
        var a = await ExplainAsync("A", "IAM.Product.Cards", shop.First);
        Assert.Equal("allow", a.GetProperty("outcome").GetString());
        var reasons = a.GetProperty("reasons").EnumerateArray().ToArray();
        Assert.Contains(reasons, r => r.GetProperty("stage").GetString() == "application" && r.GetProperty("code").GetString() == "admitted");
        Assert.Contains(reasons, r => r.GetProperty("stage").GetString() == "source" &&
            r.GetProperty("assignment").GetString() == "主管" && r.GetProperty("feature").GetString() == "Browse" &&
            r.GetProperty("organization").GetGuid() == shop.First && r.GetProperty("rule").GetString() == "organization");
        Assert.Equal("plain", a.GetProperty("fields").GetProperty("costAmount").GetString());
        Assert.Equal("masked", a.GetProperty("fields").GetProperty("customerPhone").GetString());
        Assert.DoesNotContain("13812345678", a.ToString());
        Assert.DoesNotContain("3000", a.GetProperty("fields").ToString());
        Assert.Equal("hidden", (await ExplainAsync("B", "IAM.Product.Cards")).GetProperty("fields").GetProperty("costAmount").GetString());
        var edit = await ExplainAsync("A", "IAM.Product.Edit", shop.First);
        Assert.Equal(a.GetProperty("revision").GetString(), edit.GetProperty("revision").GetString());
        Assert.Equal("deny", edit.GetProperty("outcome").GetString());
        Assert.Contains("outsideRange", edit.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await shop.Gateway.GetAsync("/api/iam/products/edit/A")).StatusCode);
        Assert.Equal("allow", (await ExplainAsync("D", "IAM.Product.Edit")).GetProperty("outcome").GetString());
        Assert.Equal(HttpStatusCode.OK, (await shop.Gateway.GetAsync("/api/iam/products/edit/D")).StatusCode);

        const string code = "IAM.Product.Cards";
        var injected = new { application = "IAM", subject, api = code, operation = code, resource = "Product",
            record = "A", projectMember = true };
        Assert.Equal(HttpStatusCode.BadRequest, (await analyst.PostAsJsonAsync(Endpoint, injected)).StatusCode);
        var unsupported = new ExplainPermissionInput(subject, "IAM", "Unregistered", "Unregistered", null, "Product", "A");
        var unknown = await analyst.PostAsJsonAsync(Endpoint, unsupported);
        unknown.EnsureSuccessStatusCode();
        Assert.Equal("indeterminate", (await unknown.Content.ReadFromJsonAsync<ExplanationDto>())!.Outcome);

        revision = (await shop.Admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        scopes[Cards] = "policy:项目";
        var condition = new { type = "and", children = new[] { new { type = "relation", name = "projectMember" } } };
        (await shop.Admin.PutAsJsonAsync(path, new
        {
            revision, scopes, reads, features = new[] { "Browse" }, policy = new { name = "项目", version = 0, condition }
        })).EnsureSuccessStatusCode();
        Assert.Equal("deny", (await ExplainAsync("A", code)).GetProperty("outcome").GetString());
        await shop.ChangeProjectsAsync("生产一");
        var member = await ExplainAsync("A", code);
        Assert.Equal("allow", member.GetProperty("outcome").GetString());
        Assert.Equal("masked", member.GetProperty("fields").GetProperty("customerPhone").GetString());
        Assert.DoesNotContain("projectMember", member.ToString());
        var actual = (await shop.Gateway.GetFromJsonAsync<JsonElement>("/api/iam/products/cards")).GetProperty("items");
        Assert.Equal("138****5678", actual[0].GetProperty("customerPhone").GetString());
        await shop.ChangeProjectsAsync(null);
        Assert.Equal("deny", (await ExplainAsync("A", code)).GetProperty("outcome").GetString());
        await shop.ChangeProjectsAsync("生产一");

        var manager = (await shop.Admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=expert"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var scope = new SetDelegationInput([subject], [shop.First], [], [], ["IAM"], [], null, null, 0);
        (await shop.Admin.PutAsJsonAsync($"/api/iam/delegations/{manager}", scope)).EnsureSuccessStatusCode();
        var reduced = await ExplainAsync("A", code, shop.First);
        Assert.DoesNotContain("主管", reduced.ToString());
        Assert.DoesNotContain("source", reduced.GetProperty("reasons").EnumerateArray()
            .Select(r => r.GetProperty("stage").GetString()));
        async Task<string> DeniedAsync(Guid user, Guid org, string record, HttpStatusCode status)
        {
            var input = new ExplainPermissionInput(user, "IAM", code, code, org, "Product", record);
            var response = await analyst.PostAsJsonAsync(Endpoint, input);
            Assert.Equal(status, response.StatusCode);
            return await response.Content.ReadAsStringAsync();
        }
        Assert.Equal(await DeniedAsync(subject, shop.First, "B", HttpStatusCode.NotFound),
            await DeniedAsync(subject, shop.First, "private/path", HttpStatusCode.NotFound));
        Assert.Equal(await DeniedAsync(manager, shop.First, "A", HttpStatusCode.Forbidden),
            await DeniedAsync(Guid.NewGuid(), shop.First, "A", HttpStatusCode.Forbidden));
        Assert.Equal(string.Empty, await DeniedAsync(subject, shop.Second, "B", HttpStatusCode.Forbidden));
        shop.StopMembershipProvider();
        var unavailable = await ExplainAsync("A", code, shop.First);
        Assert.Equal("indeterminate", unavailable.GetProperty("outcome").GetString());
        Assert.Empty(unavailable.GetProperty("fields").EnumerateObject());
        var audit = await shop.Admin.GetStringAsync("/api/iam/audit");
        Assert.Contains("PermissionExplained", audit);
        Assert.DoesNotContain("private/path", audit);
        Assert.DoesNotContain("13812345678", audit);
    }
}
