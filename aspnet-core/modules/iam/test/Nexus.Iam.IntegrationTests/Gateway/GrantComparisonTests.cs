using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class GrantComparisonTests
{
    private const string Roles = "/api/iam/roles";
    private const string Users = "/api/iam/users";

    public GrantComparisonTests()
    {
    }

    [Fact]
    public async Task Replay_preserves_both_assignment_permissions_from_different_roles_and_account_state()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var user = await ReaderAsync(admin);
        foreach (var permission in new[] { "IAM.Users", "IAM.Roles" })
            (await admin.PostAsJsonAsync(Roles, new { name = permission, permissions = new[] { permission } }))
                .EnsureSuccessStatusCode();
        var path = $"{Users}/{user}/roles";
        var both = new { roles = new[] { "Reader", "IAM.Users", "IAM.Roles" } };
        (await admin.PutAsJsonAsync(path, both)).EnsureSuccessStatusCode();
        await PublishAsync(fixture, "IAM", "IAM.User.AssignRoles");
        await GrantAsync(admin, "IAM", "Assignment");

        var report = await CompareAsync(fixture, user, "IAM");
        Assert.Equal(user, report.UserId);
        Assert.Equal("1.0.0", report.ModuleVersion);
        Assert.Equal(1, report.Revision);
        Assert.Equal(3, report.Roles.Count);
        Assert.Equal(24, report.Rows.Count);
        Assert.Equal(8, report.Rows.Count(r => r.Required.SequenceEqual(["IAM.Users"])));
        Assert.Equal(5, report.Rows.Count(r => r.Required.SequenceEqual(["IAM.Roles"])));
        Assert.Equal(3, report.Rows.Count(r => r.Required.SequenceEqual(["IAM.Applications"])));
        Assert.Equal(4, report.Rows.Count(r => r.Required.SequenceEqual(["IAM.Clients"])));
        Assert.Single(report.Rows, r => r.Required.SequenceEqual(["IAM.Audit"]));
        Assert.Single(report.Rows, r => r.Required.SequenceEqual(["IAM.Sessions"]));
        Assert.True(report.Rows.Single(r => r.Operation == "IAM.Access").Legacy);
        var row = report.Rows.Single(r => r.Operation == "IAM.User.AssignRoles");
        Assert.Equal(["IAM.Users", "IAM.Roles"], row.Required);
        Assert.Equal("Trial.Assign", row.Api);
        Assert.True(row.Legacy);
        Assert.True(row.Candidate);
        Assert.Equal(GrantDifference.Equivalent, row.Difference);
        Assert.Equal(HttpStatusCode.NoContent, (await gateway.PutAsJsonAsync(path, both)).StatusCode);
        Assert.Equal(1, target.BusinessRequests);

        (await admin.PutAsJsonAsync($"{Users}/{user}/active", new { isActive = false })).EnsureSuccessStatusCode();
        var disabled = await CompareAsync(fixture, user, "IAM");
        Assert.All(disabled.Rows, r => Assert.False(r.Legacy));
        Assert.False(disabled.Rows.Single(r => r.Operation == "IAM.User.AssignRoles").Candidate);
        Assert.Equal(HttpStatusCode.Unauthorized, (await gateway.PutAsJsonAsync(path, both)).StatusCode);
        Assert.Equal(1, target.BusinessRequests);
    }

    [Fact]
    public async Task Offline_file_report_separates_admission_workbench_and_business_routes()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var user = await ReaderAsync(admin);
        await fixture.GrantAsync("File.Access");
        await PublishAsync(fixture, "File", "File.Workbench");
        await GrantAsync(admin, "File", "Assignment");

        using var auth = fixture.Auth();
        await fixture.LoginSessionAsync(auth, "reader");
        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Site"] = "File" }).Build();
        var host = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s => s.ConfigureAll<OpenIdConnectOptions>(
                options => options.BackchannelHttpHandler = fixture.IssuerHandler())));
        await hosts.StartHostAsync(host);
        using var gateway = host.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        gateway.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(gateway, auth, "file-web"));
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync("/bff/user")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync("/bff/user/workbench")).StatusCode);
        var report = await CompareAsync(fixture, user, "File");
        Assert.True(report.Rows.Single(r => r.Operation == "File.Access").Legacy);
        Assert.Equal(GrantDifference.Expanded, report.Rows.Single(r => r.Operation == "File.Workbench").Difference);
        Assert.False(report.CanSwitch(user, "File", "Trial", 1, "File.Workbench", "Trial.Assign"));
        Assert.Equal(62, report.Rows.Count);
        Assert.Equal(60, report.Rows.Count(r => r.Difference == GrantDifference.Unmapped));
        Assert.True(report.Rows.Single(r => r.Operation == "File.Upload.Upload").Legacy);
        await fixture.GrantAsync("File.Workbench");
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync("/bff/user/workbench")).StatusCode);

        var matched = await CompareAsync(fixture, user, "File");
        Assert.True(matched.CanSwitch(user, "File", "Trial", 1, "File.Workbench", "Trial.Assign"));
        Assert.False(matched.CanSwitch(user, "File", "Trial", 2, "File.Workbench", "Trial.Assign"));
        Assert.False(matched.CanSwitch(user, "File", "Trial", 1, "File.Workbench", "Trial.Other"));
        Assert.False(matched.CanSwitch(user, "File", "Trial", 1, "File.Upload.Upload", "Trial.Assign"));

        fixture.Settings["DOTNET_ENVIRONMENT"] = "Testing";
        var output = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            await DbMigrator.Bootstrap.RunAsync(fixture.Settings, "compare-grants", user.ToString(), "File", "Trial", "1", output);
            var json = JsonSerializer.Deserialize<JsonElement>(await System.IO.File.ReadAllTextAsync(output));
            var row = json.GetProperty("rows").EnumerateArray().Single(r => r.GetProperty("operation").GetString() == "File.Workbench");
            Assert.Equal("Equivalent", row.GetProperty("difference").GetString());
            Assert.True(row.GetProperty("legacy").GetBoolean());
            Assert.True(row.GetProperty("candidate").GetBoolean());
        }
        finally
        {
            System.IO.File.Delete(output);
        }
    }

    [Fact]
    public async Task New_and_revoked_capabilities_are_expansions_and_missing_ownership_is_not_global_access()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var user = await ReaderAsync(admin);
        await fixture.GrantAsync("IAM.Users");
        using var publisher = ManifestTests.Publisher(fixture, "trial", "Trial", "IAM");
        var manifest = new
        {
            schemaVersion = "1.0", moduleVersion = "1.0.0", baseRevision = "0",
            features = new[] { new { code = "Directory", name = "人员目录" } },
            resources = new[] { new { code = "User", name = "用户", classification = "controlled", fields = Array.Empty<object>() } },
            apis = new[] { "IAM.User.List", "IAM.User.Reveal" }.Select(operation => new
            {
                code = "Trial." + operation, name = operation, operation, mode = "feature", enabled = true,
                subjects = new[] { "user" }, linkedFeatures = "Directory",
                uses = new[] { new { resource = "User", action = "read", purpose = "view",
                    fieldCeiling = new { }, contributingFeatures = new[] { "Directory" } } },
                routes = new[] { new { method = "GET", path = "/trial/" + operation } }
            })
        };
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Trial/manifest", manifest))
            .EnsureSuccessStatusCode();
        await GrantAsync(admin, "IAM", "Directory");
        var report = await CompareAsync(fixture, user, "IAM");
        var added = report.Rows.Single(r => r.Operation == "IAM.User.Reveal");
        Assert.Empty(added.Required);
        Assert.Equal(GrantDifference.Expanded, added.Difference);
        var list = report.Rows.Single(r => r.Operation == "IAM.User.List");
        Assert.True(list.Legacy);
        Assert.Null(list.Candidate);
        Assert.Equal(GrantDifference.UnresolvedScope, list.Difference);
        const string operation = "IAM.User.List";
        var review = new GrantReview(user, "IAM", "Trial", 1, operation, "ROW-43");
        Assert.False(report.CanSwitch(user, "IAM", "Trial", 1, operation, "Trial.IAM.User.List"));
        Assert.True(report.CanSwitch(user, "IAM", "Trial", 1, operation, "Trial.IAM.User.List", review));

        var reader = await ReaderRoleAsync(admin);
        (await admin.PutAsJsonAsync(reader, new { permissions = new[] { "IAM.Access" } })).EnsureSuccessStatusCode();
        var revoked = await CompareAsync(fixture, user, "IAM");
        Assert.Equal(GrantDifference.Expanded, revoked.Rows.Single(r => r.Operation == "IAM.User.List").Difference);
        Assert.False(revoked.CanSwitch(user, "IAM", "Trial", 1, operation, "Trial.IAM.User.List", review));
        await GrantAsync(admin, "IAM");
        var removed = await CompareAsync(fixture, user, "IAM");
        Assert.Equal(GrantDifference.Equivalent, removed.Rows.Single(r => r.Operation == "IAM.User.List").Difference);
    }

    [Fact]
    public async Task Unavailable_or_restricted_candidate_never_replays_a_write_or_suppresses_the_original()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var user = await ReaderAsync(admin);
        await fixture.GrantAsync("IAM.Roles");
        const string operation = "IAM.Role.Create";
        await PublishAsync(fixture, "IAM", operation);

        async Task<GrantComparisonRow> ReplayAsync(string name, long revision)
        {
            var comparison = CompareAsync(fixture, user, "IAM", revision);
            using var response = await gateway.PostAsJsonAsync(Roles, new { name, permissions = Array.Empty<string>() });
            var report = await comparison;
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            Assert.Single((await admin.GetFromJsonAsync<JsonElement[]>(Roles))!,
                r => r.GetProperty("name").GetString() == name);
            return report.Rows.Single(r => r.Operation == operation);
        }

        var missing = await ReplayAsync("Unavailable", 2);
        Assert.True(missing.Legacy);
        Assert.Null(missing.Candidate);
        Assert.Equal(GrantDifference.Unavailable, missing.Difference);
        Assert.Equal(1, target.BusinessRequests);
        var restricted = await ReplayAsync("Restricted", 1);
        Assert.Equal(GrantDifference.Restricted, restricted.Difference);
        Assert.False(restricted.Candidate);
        Assert.Null(restricted.Review);
        Assert.Equal(2, target.BusinessRequests);

        var review = new GrantReview(user, "IAM", "Trial", 1, operation, "GOV-39");
        var approved = await CompareAsync(fixture, user, "IAM", 1, review);
        var confirmed = approved.Rows.Single(r => r.Operation == operation);
        Assert.Equal(GrantDifference.ConfirmedRestriction, confirmed.Difference);
        Assert.Equal("GOV-39", confirmed.Review);
        await GrantAsync(admin, "IAM", "Assignment");
        var change = "/api/iam/applications/IAM/modules/Trial/manifest/overrides/Trial.Assign";
        (await admin.PutAsJsonAsync(change, new { revision = "r1", disabled = true })).EnsureSuccessStatusCode();
        var updated = await CompareAsync(fixture, user, "IAM", 2, review);
        Assert.Equal(GrantDifference.Restricted, updated.Rows.Single(r => r.Operation == operation).Difference);
        Assert.Equal(2, target.BusinessRequests);
    }

    private static async Task<Guid> ReaderAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement>(Users + "?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();

    private static async Task<string> ReaderRoleAsync(HttpClient admin)
    {
        var id = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(r => r.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        return $"{Roles}/{id}";
    }

    private static async Task GrantAsync(HttpClient admin, string application, params string[] features)
    {
        var path = await ReaderRoleAsync(admin) + "/features/" + application;
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        var revision = state.GetProperty("revision").GetString();
        (await admin.PutAsJsonAsync(path, new { revision, features })).EnsureSuccessStatusCode();
    }

    private static async Task PublishAsync(AdminFixture fixture, string application, string operation)
    {
        using var publisher = ManifestTests.Publisher(fixture, "trial", "Trial", application);
        var manifest = new
        {
            schemaVersion = "1.0", moduleVersion = "1.0.0", baseRevision = "0", resources = Array.Empty<string>(),
            features = new[] { new { code = "Assignment", name = "候选授权" } },
            apis = new[]
            {
                new
                {
                    code = "Trial.Assign", name = "候选操作", operation, mode = "feature", enabled = true,
                    subjects = new[] { "user" }, uses = Array.Empty<string>(), linkedFeatures = "Assignment",
                    routes = new[] { new { method = "PUT", path = "/trial/assignment" } }
                }
            }
        };
        (await publisher.PutAsJsonAsync($"/authorization/v1/applications/{application}/modules/Trial/manifest", manifest))
            .EnsureSuccessStatusCode();
    }

    private static async Task<GrantReport> CompareAsync(AdminFixture fixture, Guid user, string application,
        long revision = 1, GrantReview? review = null)
    {
        using var scope = fixture.Routes().ServiceProvider.CreateScope();
        var comparison = scope.ServiceProvider.GetRequiredService<GrantComparison>();
        return await comparison.CompareAsync(user, application, "Trial", revision, CancellationToken.None, review);
    }
}
