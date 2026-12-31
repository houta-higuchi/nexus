using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Security.Claims;
using Volo.Abp.Security.Claims;
using Volo.Abp.Authorization;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class IamMigrationTests
{
    private const string Users = "/api/iam/users";
    private const string Roles = "/api/iam/roles";
    private const string Management = "IamManagement";
    private const string Profiles = "IamProfiles";

    public IamMigrationTests()
    {
    }

    private static Task RunAsync(AdminFixture fixture, string step, string module, string revision, params string[] files)
    {
        fixture.Settings["DOTNET_ENVIRONMENT"] = "Testing";
        return DbMigrator.Bootstrap.RunAsync(fixture.Settings, ["migrate-iam", step, module, revision, .. files]);
    }

    private static async Task<string> FeaturesAsync(HttpClient admin, string name)
    {
        var id = (await admin.GetFromJsonAsync<JsonElement[]>(Roles))!
            .Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        return $"{Roles}/{id}/features/IAM";
    }

    private static async Task GrantAsync(HttpClient admin, string path, string[] features,
        Dictionary<string, string>? scopes = null)
    {
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        var revision = state.GetProperty("revision");
        (await admin.PutAsJsonAsync(path, new { revision, features, scopes = scopes ?? [] })).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task Staging_preserves_the_old_path_and_blocks_admin_lockout_and_expansion()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, _) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        await fixture.GrantAsync("IAM.Roles");
        using var publisher = ManifestTests.Publisher(fixture, "release", "Other", "IAM");
        var unexpected = JsonSerializer.Deserialize<JsonElement>(FeatureGrantTests.Manifest
            .Replace("IAM.Role.Get", "IAM.Role.List").Replace("roles/{id}", "roles")
            .Replace(",\"parameterTypes\":{\"id\":\"uuid\"}", ""));
        Assert.Equal(HttpStatusCode.BadRequest, (await publisher.PutAsJsonAsync(
            "/authorization/v1/applications/IAM/modules/Other/manifest", unexpected)).StatusCode);
        await RunAsync(fixture, "stage", Management, "0");
        var reader = await FeaturesAsync(admin, "Reader");
        var options = await admin.GetFromJsonAsync<JsonElement>(reader);
        Assert.Equal(21, options.GetProperty("apis").GetArrayLength());
        Assert.Empty(options.GetProperty("features").EnumerateArray());
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(Roles)).StatusCode);
        var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(fixture, "switch", Management, "r1"));
        Assert.Contains("administrator", blocked.Message);
        await GrantAsync(admin, reader, ["Audit.List"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync("/api/iam/audit")).StatusCode);
        blocked = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunAsync(fixture, "switch", Management, "r1"));
        Assert.Contains("Expanded", blocked.Message);
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(Roles)).StatusCode);
    }

    private static async Task<Guid> IdAsync(HttpClient admin, string name) =>
        (await admin.GetFromJsonAsync<JsonElement>(Users + "?userName=" + name))
            .GetProperty("items")[0].GetProperty("id").GetGuid();

    private static async Task<Guid> AddRecoveryAsync(HttpClient admin, HttpClient other, string[] features,
        Dictionary<string, string>? scopes = null)
    {
        (await admin.PostAsJsonAsync(Roles, new { name = "Recovery", permissions = Array.Empty<string>() }))
            .EnsureSuccessStatusCode();
        await GrantAsync(admin, await FeaturesAsync(admin, "Recovery"), features, scopes);
        var id = await IdAsync(admin, "admin");
        (await other.PutAsJsonAsync($"{Users}/{id}/roles", new { roles = new[] { "系统管理员", "Recovery" } }))
            .EnsureSuccessStatusCode();
        return id;
    }

    private static async Task<string[]> SessionAsync(HttpClient gateway) =>
        (await gateway.GetFromJsonAsync<JsonElement>("/bff/user")).GetProperty("permissions").Deserialize<string[]>()!;

    [Fact]
    public async Task Management_switch_tracks_revocations_in_the_session_gateway_service_and_recovered_account()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var direct = (await fixture.LoginAsync()).Api;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        await fixture.GrantAsync("IAM.Users", "IAM.Roles", "IAM.Applications", "IAM.Clients", "IAM.Sessions", "IAM.Audit",
            "File.Access", "File.Workbench");
        await RunAsync(fixture, "stage", Management, "0");
        var reader = await FeaturesAsync(admin, "Reader");
        var state = await admin.GetFromJsonAsync<JsonElement>(reader);
        var all = state.GetProperty("available").EnumerateObject().Select(p => p.Name).ToArray();
        await GrantAsync(admin, reader, all);
        var adminId = await AddRecoveryAsync(admin, direct, all);
        await RunAsync(fixture, "switch", Management, "r1");
        var allowed = await SessionAsync(gateway);
        Assert.Contains("IAM.Management.Active", allowed);
        Assert.Contains("IAM.User.AssignRoles", allowed);
        Assert.DoesNotContain("IAM.Role.Get", allowed);
        var adminPath = $"{Users}/{adminId}";
        var recovery = await FeaturesAsync(admin, "Recovery");
        var revision = (await admin.GetFromJsonAsync<JsonElement>(recovery)).GetProperty("revision");
        Assert.Equal(HttpStatusCode.Conflict, (await gateway.PutAsJsonAsync(recovery,
            new { revision, features = all.Except(["User.AssignRoles"]).ToArray() })).StatusCode);
        var original = new { roles = new[] { "系统管理员", "Recovery" } };
        Assert.Equal(HttpStatusCode.Conflict, (await gateway.PutAsJsonAsync(adminPath + "/roles", new { roles = new[] { "系统管理员" } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await gateway.PutAsJsonAsync(adminPath + "/roles", original)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await gateway.PutAsJsonAsync(adminPath + "/active", new { isActive = false })).StatusCode);
        string[] lists = [Roles, "/api/iam/applications", "/api/iam/clients", "/api/iam/sessions", "/api/iam/audit"];
        foreach (var path in lists)
            Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(path)).StatusCode);
        var requests = target.BusinessRequests;
        target.FailDecision = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await gateway.GetAsync(Roles)).StatusCode);
        Assert.Equal(requests, target.BusinessRequests);
        target.FailDecision = false;
        const string explain = "/authorization/v1/explanations";
        var input = new { subject = adminId, application = "IAM", api = "Unknown", operation = "Unknown" };
        Assert.Equal(HttpStatusCode.OK, (await direct.PostAsJsonAsync(explain, input)).StatusCode);
        foreach (var remaining in new[] { "Role.List", "Audit.List" })
        {
            await GrantAsync(admin, reader, [remaining]);
            Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsJsonAsync(explain, input)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync("/api/iam/explanations", input)).StatusCode);
        }
        await GrantAsync(admin, reader, ["Role.Create"]);
        var limited = await SessionAsync(gateway);
        Assert.DoesNotContain("IAM.User.AssignRoles", limited);
        Assert.Contains("IAM.Role.Create", limited);
        foreach (var path in lists)
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(path)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(path)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PutAsJsonAsync(adminPath + "/roles", original)).StatusCode);
        Assert.Equal(requests, target.BusinessRequests);
        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var actor = (await services.Users.FindByNameAsync("reader"))!.Id;
            using var principal = services.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, actor.ToString())], "Test")));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => services.RoleService.GetListAsync(1));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => services.RegistrationService.GetApplicationsAsync(1));
        });
        (await gateway.PostAsJsonAsync(Roles, new { name = "AfterSwitch", permissions = Array.Empty<string>() }))
            .EnsureSuccessStatusCode();

        fixture.Settings["RecoveryPassword"] = "B!" + Guid.NewGuid();
        await DbMigrator.Bootstrap.RunAsync(fixture.Settings, "recover-admin", "admin");
        using var recovered = (await fixture.LoginAsync("admin", fixture.Settings["RecoveryPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        Assert.Equal(HttpStatusCode.OK, (await recovered.GetAsync(Roles)).StatusCode);
        var audit = await recovered.GetStringAsync("/api/iam/audit");
        Assert.Contains("OfflineAdminRecovery", audit);
        Assert.Contains("RoleFeaturesChanged", audit);
        Assert.Contains("switch r2", audit);

        // Two independent operators race to remove the permanent capability from different administrators.
        await GrantAsync(recovered, reader, all);
        (await recovered.PostAsJsonAsync(Users, new
        {
            userName = "backup", name = "Backup", password = "Ab1!" + Guid.NewGuid()
        })).EnsureSuccessStatusCode();
        var backup = await IdAsync(recovered, "backup");
        (await recovered.PutAsJsonAsync($"{Users}/{backup}/roles", original)).EnsureSuccessStatusCode();
        using var replica = await fixture.ReplicaAsync(direct);
        var stripped = new { roles = new[] { "系统管理员" } };
        var outcomes = await Task.WhenAll(direct.PutAsJsonAsync(adminPath + "/roles", stripped),
            replica.PutAsJsonAsync($"{Users}/{backup}/roles", stripped));
        Assert.Equal(new[] { 204, 409 }, outcomes.Select(r => (int)r.StatusCode).Order());
        var people = await direct.GetFromJsonAsync<JsonElement>(Users);
        Assert.Single(people.GetProperty("items").EnumerateArray(), item =>
            item.GetProperty("roles").EnumerateArray().Any(role => role.GetString() == "Recovery"));
    }

    [Fact]
    public async Task Profiles_need_ownership_and_review_before_cutover_and_detail_requires_a_separate_grant()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, _) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var direct = (await fixture.LoginAsync()).Api;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        await fixture.GrantAsync("IAM.Users", "IAM.Roles", "IAM.Organizations");
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        await RunAsync(fixture, "stage", Profiles, "0");
        var reader = await FeaturesAsync(admin, "Reader");
        var userId = await IdAsync(admin, "reader");
        var path = Users + "/" + userId;
        var scopes = new Dictionary<string, string>
        {
            ["User.View/IAM.User.List/User/Read/List"] = "self",
            ["User.View/IAM.User.Get/User/Read/Detail"] = "self",
            ["User.Edit/IAM.User.Update/User/Read/Visibility"] = "self",
            ["User.Edit/IAM.User.Update/User/Edit/Save"] = "self"
        };
        string[] features = ["User.View", "User.Edit"];
        await GrantAsync(admin, reader, features, scopes);
        var adminId = await AddRecoveryAsync(admin, direct, features, scopes);
        var file = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            var approvals = from id in new[] { adminId, userId }
                            from operation in new[] { "IAM.User.List", "IAM.User.Update" }
                            select new { userId = id, application = "IAM", module = Profiles, revision = 1, operation, reference = "ROW-40" };
            await System.IO.File.WriteAllTextAsync(file, JsonSerializer.Serialize(approvals));
            var blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(fixture, "switch", Profiles, "r1", file));
            Assert.Contains("ownership", blocked.Message);
            Assert.Equal(2, (await gateway.GetFromJsonAsync<JsonElement>(Users)).GetProperty("total").GetInt32());
            const string orgs = "/api/iam/organizations";
            (await direct.PostAsJsonAsync(orgs, new { name = "一厂", kind = "工厂" })).EnsureSuccessStatusCode();
            var primaryId = (await direct.GetFromJsonAsync<JsonElement>(orgs)).GetProperty("items")[0].GetProperty("id").GetGuid();
            var change = new { primaryId, organizationIds = new[] { primaryId }, version = 0 };
            (await direct.PutAsJsonAsync($"{orgs}/members/{adminId}", change)).EnsureSuccessStatusCode();
            (await admin.PutAsJsonAsync($"{orgs}/members/{userId}", change)).EnsureSuccessStatusCode();
            blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(fixture, "switch", Profiles, "r1"));
            Assert.Contains("UnresolvedScope", blocked.Message);
            var unbound = new Dictionary<string, string>(scopes)
            {
                ["User.View/IAM.User.List/User/Read/List"] = "organization"
            };
            await GrantAsync(admin, reader, features, unbound);
            blocked = await Assert.ThrowsAsync<InvalidOperationException>(() => RunAsync(fixture, "switch", Profiles, "r1", file));
            Assert.Contains("IAM.User.List", blocked.Message);
            await GrantAsync(admin, reader, features, scopes);
            await RunAsync(fixture, "switch", Profiles, "r1", file);
        }
        finally
        {
            System.IO.File.Delete(file);
        }
        var limited = await gateway.GetFromJsonAsync<JsonElement>(Users);
        Assert.Equal(1, limited.GetProperty("total").GetInt32());
        Assert.Equal(userId, limited.GetProperty("items")[0].GetProperty("id").GetGuid());
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(path)).StatusCode);
        await GrantAsync(admin, reader, [.. features, "User.Detail"], scopes);
        var detail = await gateway.GetFromJsonAsync<JsonElement>(path);
        Assert.False(detail.TryGetProperty("email", out _));
        Assert.Equal(["name"], detail.GetProperty("writableFields").Deserialize<string[]>()!);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PutAsJsonAsync(path, new { phoneNumber = "13000000000" })).StatusCode);
        (await gateway.PutAsJsonAsync(path, new { name = "更名" })).EnsureSuccessStatusCode();
        Assert.Equal("更名", (await gateway.GetFromJsonAsync<JsonElement>(path)).GetProperty("name").GetString());
        var remove = new { organizationIds = Array.Empty<Guid>(), primaryId = (Guid?)null, version = 1 };
        (await admin.PutAsJsonAsync($"/api/iam/organizations/members/{userId}", remove)).EnsureSuccessStatusCode();
        Assert.Equal(0, (await gateway.GetFromJsonAsync<JsonElement>(Users)).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await direct.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Rollback_keeps_revocations_closes_unproven_routes_and_leaves_the_file_session_unchanged()
    {
        await using var fixture = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var (client, target) = await FeatureGrantTests.StartAsync(fixture, hosts);
        using var gateway = client;
        using var direct = (await fixture.LoginAsync()).Api;
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        await fixture.GrantAsync("IAM.Users", "IAM.Roles", "File.Access", "File.Workbench");
        using var auth = fixture.Auth();
        await fixture.LoginSessionAsync(auth, "reader");
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Site"] = "File" }).Build();
        var host = await WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s => s.ConfigureAll<OpenIdConnectOptions>(
                options => options.BackchannelHttpHandler = fixture.IssuerHandler())));
        await hosts.StartHostAsync(host);
        using var file = host.GetTestClient();
        file.BaseAddress = new Uri(config["File:Home"]!);
        file.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(file, auth, "file-web"));
        Assert.Equal(HttpStatusCode.OK, (await file.GetAsync("/bff/user/workbench")).StatusCode);
        await RunAsync(fixture, "stage", Management, "0");
        var reader = await FeaturesAsync(admin, "Reader");
        var state = await admin.GetFromJsonAsync<JsonElement>(reader);
        var all = state.GetProperty("available").EnumerateObject().Select(p => p.Name).ToArray();
        var operations = all.Where(f => f.StartsWith("User.") || f.StartsWith("Role.")).ToArray();
        await GrantAsync(admin, reader, operations);
        await AddRecoveryAsync(admin, direct, all);
        await RunAsync(fixture, "switch", Management, "r1");
        Assert.Equal(HttpStatusCode.OK, (await gateway.GetAsync(Roles)).StatusCode);
        await GrantAsync(admin, reader, operations.Except(["Role.List", "Role.GetPermissions"]).ToArray());
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Roles)).StatusCode);
        var approvals = Path.Combine(AppContext.BaseDirectory, Guid.NewGuid() + ".json");
        try
        {
            var restriction = new { userId = await IdAsync(admin, "reader"), application = "IAM", module = Management,
                revision = 2, operation = "IAM.Role.List", reference = "REVOKE-40" };
            await System.IO.File.WriteAllTextAsync(approvals, JsonSerializer.Serialize(new[] { restriction }));
            await RunAsync(fixture, "rollback", Management, "r2", approvals);
        }
        finally
        {
            System.IO.File.Delete(approvals);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Roles)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.GetAsync(Roles)).StatusCode);
        Assert.Equal(1, target.BusinessRequests);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync(Roles)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Roles + "/permissions")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await file.GetAsync("/bff/user/workbench")).StatusCode);
        const string history = "/api/iam/applications/IAM/modules/IamManagement/manifest";
        Assert.Contains("2.0.0", await admin.GetStringAsync(history + "/history/r2"));
        Assert.Contains("1.0.1", await admin.GetStringAsync(history));
        Assert.Contains("rollback r3", await admin.GetStringAsync("/api/iam/audit"));
        await GrantAsync(admin, reader, ["Role.Create"]);
        Assert.Equal(HttpStatusCode.Forbidden, (await admin.GetAsync(Roles + "/permissions")).StatusCode);
    }
}
