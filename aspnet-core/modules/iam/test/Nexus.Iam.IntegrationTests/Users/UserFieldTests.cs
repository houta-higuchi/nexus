using System.Security.Claims;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Iam.Users;
using Nexus.Iam.Explanations;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Gateway;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Users;

public sealed class UserFieldTests
{
    private const string Users = "/api/iam/users";
    private const string Phone = "13812345678";

    public UserFieldTests()
    {
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client) =>
        (await client.GetFromJsonAsync<JsonElement>(Users + "?userName=ticket21")).GetProperty("items")[0];

    private static async Task<string> CreateAsync(HttpClient client)
    {
        (await client.PostAsJsonAsync(Users, new { userName = "ticket21", name = "张三",
            email = "ticket21@example.org", phoneNumber = Phone, password = "Ab1!" + Guid.NewGuid() }))
            .EnsureSuccessStatusCode();
        return Users + "/" + (await ReadAsync(client)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Sparse_edits_preserve_omissions_but_honor_explicit_clears_and_required_fields()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, _) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        await fixture.GrantAsync("IAM.Users");
        var path = await CreateAsync(gateway);
        Assert.Equal(HttpStatusCode.NoContent, (await gateway.PutAsJsonAsync(path, new { name = "李四" })).StatusCode);
        var result = await ReadAsync(gateway);
        Assert.Equal("李四", result.GetProperty("name").GetString());
        Assert.Equal(Phone, result.GetProperty("phoneNumber").GetString());
        Assert.Equal("ticket21@example.org", result.GetProperty("email").GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await gateway.PutAsJsonAsync(path, new { name = (string?)null })).StatusCode);
        (await gateway.PutAsJsonAsync(path, new { phoneNumber = (string?)null })).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(gateway)).GetProperty("phoneNumber").ValueKind);
    }
    [Fact]
    public async Task Published_profiles_mask_contacts_and_reject_whole_edits_outside_role_fields()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var direct = (await fixture.LoginAsync()).Api;
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var path = await CreateAsync(admin);
        var id = Guid.Parse(path.Split('/').Last());
        const string orgs = "/api/iam/organizations";
        (await admin.PostAsJsonAsync(orgs, new { name = "一厂", kind = "工厂" })).EnsureSuccessStatusCode();
        var primaryId = (await admin.GetFromJsonAsync<JsonElement>(orgs)).GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"{orgs}/members/{id}", new { primaryId, organizationIds = new[] { primaryId }, version = 0 }))
            .EnsureSuccessStatusCode();
        var subject = (await admin.GetFromJsonAsync<JsonElement>(Users + "?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        (await admin.PutAsJsonAsync($"{orgs}/members/{subject}", new { primaryId, organizationIds = new[] { primaryId }, version = 0 }))
            .EnsureSuccessStatusCode();
        using var publisher = ManifestTests.Publisher(fixture, "release", "UserProfiles", "IAM");
        var manifest = await System.IO.File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "TestData", "user-profiles.json"));
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/UserProfiles/manifest",
            JsonSerializer.Deserialize<JsonElement>(manifest))).EnsureSuccessStatusCode();

        const string list = "User.View/IAM.User.List/User/Read/List";
        const string detail = "User.View/IAM.User.Get/User/Read/Detail";
        const string edit = "User.Edit/IAM.User.Update/User/Edit/Save";
        const string visible = "User.Edit/IAM.User.Update/User/Read/Visibility";
        var reader = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        var role = $"/api/iam/roles/{reader}/features/IAM";
        var filterAllowed = false;
        async Task GrantAsync(string mode, params string[] writes)
        {
            var state = await admin.GetFromJsonAsync<JsonElement>(role);
            Assert.Contains(edit + "/phoneNumber", state.GetProperty("writeOptions").Deserialize<string[]>()!);
            var revision = state.GetProperty("revision").GetString();
            var scopes = new[] { list, detail, visible, edit }.ToDictionary(key => key, _ => "all");
            var reads = new Dictionary<string, string>
            {
                [list + "/phoneNumber"] = mode, [detail + "/phoneNumber"] = mode,
                [list + "/userName"] = "plain", [detail + "/userName"] = "plain"
            };
            var features = new[] { "User.View", "User.Edit" };
            var queries = filterAllowed ? new[] { list + "/userName/filter" } : [];
            (await admin.PutAsJsonAsync(role, new { revision, features, scopes, reads, writes, queries })).EnsureSuccessStatusCode();
        }

        await GrantAsync("masked");
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Users)).StatusCode);
        Assert.Equal(0, target.BusinessRequests);
        await fixture.GrantAsync("IAM.Users", "IAM.Roles");
        const string endpoint = "/api/iam/explanations";
        ExplainPermissionInput Input(string code) => new ExplainPermissionInput(subject, "IAM", code, code, null, "User", id.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync(endpoint, Input("IAM.User.Get"))).StatusCode);
        const string simulate = "/api/iam/simulations";
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync(simulate, new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync(simulate + "/commit", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync("/api/iam/audit")).StatusCode);
        Assert.Equal(0, target.BusinessRequests);
        await fixture.GrantAsync("IAM.Audit");
        async Task<ExplanationDto> ExplainAsync(string code)
        {
            var response = await gateway.PostAsJsonAsync(endpoint, Input(code));
            response.EnsureSuccessStatusCode();
            Assert.DoesNotContain(Phone, await response.Content.ReadAsStringAsync());
            return (await response.Content.ReadFromJsonAsync<ExplanationDto>())!;
        }
        var explanation = await ExplainAsync("IAM.User.Get");
        Assert.Equal("allow", explanation.Outcome);
        Assert.Equal("masked", explanation.Fields["phoneNumber"]);
        Assert.Equal("hidden", explanation.Fields["email"]);
        Assert.Equal(["name"], (await ExplainAsync("IAM.User.Update")).WritableFields);
        Assert.Contains("PermissionExplained", await gateway.GetStringAsync("/api/iam/audit"));
        var before = await gateway.GetFromJsonAsync<JsonElement>(role);
        var escalation = new
        {
            revision = before.GetProperty("revision"), features = before.GetProperty("features"),
            scopes = before.GetProperty("scopes"), reads = before.GetProperty("reads"),
            writes = new[] { edit + "/phoneNumber" }
        };
        var samples = new[] { Input("IAM.User.Get") };
        var reduced = new
        {
            role = reader, application = "IAM", samples,
            change = new { escalation.revision, escalation.features, escalation.scopes }
        };
        var preview = await gateway.PostAsJsonAsync(simulate, reduced);
        preview.EnsureSuccessStatusCode();
        Assert.DoesNotContain(Phone, await preview.Content.ReadAsStringAsync());
        var simulated = (await preview.Content.ReadFromJsonAsync<SimulationDto>())!;
        var delta = Assert.Single(simulated.Records);
        Assert.Equal("changed", delta.Change);
        Assert.Equal("masked", delta.Before.Fields["phoneNumber"]);
        Assert.Equal("hidden", delta.After.Fields["phoneNumber"]);
        var simulation = new { role = reader, application = "IAM", samples, change = escalation };
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync(simulate, simulation)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync(simulate + "/commit",
            new { simulation, simulated.Baseline })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PutAsJsonAsync(role, escalation)).StatusCode);
        Assert.Equal(before.GetProperty("revision").GetString(),
            (await admin.GetFromJsonAsync<JsonElement>(role)).GetProperty("revision").GetString());
        var unfiltered = await gateway.GetFromJsonAsync<JsonElement>(Users);
        Assert.Contains(unfiltered.GetProperty("items").EnumerateArray(),
            item => item.GetProperty("userName").GetString() == "ticket21");
        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            using var principal = services.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, subject.ToString())], "Test")));
            var result = await services.UserService.GetListAsync("ticket21", 1, 10);
            Assert.Equal(0, result.Total);
            Assert.Empty(result.Items);
        });
        var denied = await gateway.GetFromJsonAsync<JsonElement>(Users + "?userName=ticket21");
        Assert.Equal(0, denied.GetProperty("total").GetInt32());
        Assert.Empty(denied.GetProperty("items").EnumerateArray());
        filterAllowed = true;
        await GrantAsync("masked");
        var row = await ReadAsync(gateway);
        var profile = await gateway.GetFromJsonAsync<JsonElement>(path);
        foreach (var record in new[] { row, profile })
        {
            Assert.Equal("138****5678", record.GetProperty("phoneNumber").GetString());
            foreach (var hidden in new[] { "email", "isActive", "isLocked", "creationTime",
                "lastLoginTime", "lastModificationTime", "roles" })
                Assert.False(record.TryGetProperty(hidden, out _), hidden);
            Assert.Equal(["name"], record.GetProperty("writableFields").Deserialize<string[]>()!);
            Assert.Equal(["phoneNumber"], record.GetProperty("maskedFields").Deserialize<string[]>()!);
            Assert.DoesNotContain(Phone, record.ToString());
        }
        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var actor = (await services.Users.FindByNameAsync("reader"))!.Id;
            using var principal = services.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, actor.ToString())], "Test")));
            Assert.DoesNotContain(Phone, JsonSerializer.Serialize(await services.UserService.GetAsync(id)));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
                services.UserService.UpdateAsync(id, new UpdateUserInput { PhoneNumber = null }));
        });
        (await gateway.PutAsJsonAsync(path, new { name = "李四" })).EnsureSuccessStatusCode();
        foreach (var phoneNumber in new string?[] { Phone, null, "13900000000" })
        {
            var mixed = new { name = "不得写入", phoneNumber };
            Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PutAsJsonAsync(path, mixed)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await direct.PutAsJsonAsync(path, mixed)).StatusCode);
        }
        var audit = await admin.GetStringAsync("/api/iam/audit");
        Assert.Contains("UserFieldWriteDenied", audit);
        Assert.DoesNotContain(Phone, audit);
        await GrantAsync("plain", edit + "/phoneNumber");
        var unchanged = await ReadAsync(gateway);
        Assert.Equal("李四", unchanged.GetProperty("name").GetString());
        Assert.Equal(Phone, unchanged.GetProperty("phoneNumber").GetString());
        (await gateway.PutAsJsonAsync(path, new { phoneNumber = (string?)null })).EnsureSuccessStatusCode();
        Assert.Equal(JsonValueKind.Null, (await ReadAsync(gateway)).GetProperty("phoneNumber").ValueKind);
        await GrantAsync("hidden");
        var changed = await ExplainAsync("IAM.User.Get");
        Assert.NotEqual(explanation.Revision, changed.Revision);
        Assert.Equal("hidden", changed.Fields["phoneNumber"]);
        Assert.False((await ReadAsync(gateway)).TryGetProperty("phoneNumber", out _));
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PutAsJsonAsync(path, new { phoneNumber = Phone })).StatusCode);
        var latest = await admin.GetFromJsonAsync<JsonElement>(role);
        (await admin.PutAsJsonAsync(role, new { revision = latest.GetProperty("revision"), features = Array.Empty<string>() }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Users)).StatusCode);
    }
}
