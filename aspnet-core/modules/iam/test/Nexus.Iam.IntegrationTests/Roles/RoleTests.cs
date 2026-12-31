using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Users;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Roles;

public class RoleTests
{
    public RoleTests()
    {
    }

    private const string Roles = "/api/iam/roles";
    private const string Users = "/api/iam/users";

    [Fact]
    public async Task Creation_checks_permission_before_input_and_legacy_updates_keep_the_role_name()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        Task<HttpResponseMessage> CreateAsync(string? name, string[]? permissions) =>
            api.PostAsJsonAsync(Roles, new { name, permissions });

        Assert.Equal(HttpStatusCode.Forbidden, (await CreateAsync(" ", null)).StatusCode);
        await fixture.GrantAsync("IAM.Roles");
        var name = new string('A', 64);
        foreach (var invalid in new (string? Name, string[]? Permissions)[]
                 { (null, []), (" ", []), (name + "A", []), ("Reader", null) })
        {
            using var response = await CreateAsync(invalid.Name, invalid.Permissions);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Nexus.Iam:InvalidRole", error.GetProperty("code").GetString());
        }

        Assert.Equal(HttpStatusCode.NoContent, (await CreateAsync($" {name} ", [])).StatusCode);
        var created = (await api.GetFromJsonAsync<Role[]>(Roles))!.Single(r => r.Name == name);
        var legacy = new { name = "Renamed", permissions = new[] { "IAM.Access" } };
        Assert.Equal(HttpStatusCode.NoContent, (await api.PutAsJsonAsync($"{Roles}/{created.Id}", legacy)).StatusCode);
        var updated = (await api.GetFromJsonAsync<Role[]>(Roles))!.Single(r => r.Id == created.Id);
        Assert.Equal(name, updated.Name);
        Assert.Equal(["IAM.Access"], updated.Permissions);
    }

    [Fact]
    public async Task Maintain_independent_grants_and_protect_system_role()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var provider = services.Contexts;
            var db = await provider.GetDbContextAsync();
            db.Applications.Add(new BusinessApplication("Desk", "Desk", "https://desk.example.org/", true));
        });
        var input = new { name = "Viewer", permissions = new[] { "Desk.Access", "IAM.Users", "IAM.Users" } };
        Assert.Equal(HttpStatusCode.Forbidden, (await api.PostAsJsonAsync(Roles, input)).StatusCode);
        await fixture.GrantAsync("IAM.Roles");
        using var invalid = await api.GetAsync(Roles + "?page=0");
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Empty(await invalid.Content.ReadAsByteArrayAsync());
        using var missing = await api.DeleteAsync($"{Roles}/{Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Empty(await missing.Content.ReadAsByteArrayAsync());
        Assert.Empty((await api.GetFromJsonAsync<Role[]>(Roles + "?page=2"))!);
        Assert.Empty((await api.GetFromJsonAsync<string[]>(Roles + "/permissions?page=2"))!);
        Assert.Contains("Desk.Access", (await api.GetFromJsonAsync<string[]>(Roles + "/permissions"))!);
        Assert.Equal(HttpStatusCode.NoContent, (await api.PostAsJsonAsync(Roles, input)).StatusCode);
        var duplicate = await api.PostAsJsonAsync(Roles, input);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        var error = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Nexus.Iam:DuplicateRole", error.GetProperty("code").GetString());
        Assert.Equal("角色名称已存在", error.GetProperty("message").GetString());
        var roles = await api.GetFromJsonAsync<Role[]>(Roles);
        var viewer = roles!.Single(r => r.Name == input.name);
        Assert.Equal(["Desk.Access", "IAM.Users"], viewer.Permissions.Order());
        var system = roles!.Single(r => r.Name == "系统管理员");
        using var deletion = await api.DeleteAsync($"{Roles}/{system.Id}");
        using var update = await api.PutAsJsonAsync($"{Roles}/{system.Id}", new { permissions = Array.Empty<string>() });
        foreach (var denial in new[] { deletion, update })
        {
            Assert.Equal(HttpStatusCode.Conflict, denial.StatusCode);
            var body = await denial.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Nexus.Iam:ProtectedRole", body.GetProperty("code").GetString());
            Assert.Equal("系统管理员授权受保护", body.GetProperty("message").GetString());
        }
        var retained = (await api.GetFromJsonAsync<Role[]>(Roles))!.Single(r => r.Id == system.Id);
        Assert.Equal(system.Permissions, retained.Permissions);
        Assert.Contains("IAM.Users", retained.Permissions);
        Assert.Contains("IAM.Roles", retained.Permissions);
        var path = $"{Roles}/{viewer.Id}";
        Assert.Equal(HttpStatusCode.BadRequest, (await api.PutAsJsonAsync(path, new { permissions = new[] { "IAM.Unknown" } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await api.PutAsJsonAsync(path, new { permissions = new[] { "IAM.Access" } })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await api.DeleteAsync(path)).StatusCode);
        Assert.DoesNotContain((await api.GetFromJsonAsync<Role[]>(Roles))!, r => r.Id == viewer.Id);
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var provider = services.Contexts;
            var db = await provider.GetDbContextAsync();
            for (var i = 0; i < 51; i++)
            {
                db.Applications.Add(new BusinessApplication($"ZZ{i:D2}", "Extra", "https://extra.example.org/", true));
                db.Add(new IdentityRole(Guid.NewGuid(), $"Extra{i:D2}"));
            }
        });
        Assert.Equal(50, (await api.GetFromJsonAsync<Role[]>(Roles))!.Length);
        Assert.NotEmpty((await api.GetFromJsonAsync<Role[]>(Roles + "?page=2"))!);
        Assert.Contains("ZZ50.Access", (await api.GetFromJsonAsync<string[]>(Roles + "/permissions?page=2"))!);
        (await api.PostAsJsonAsync(Roles, new { name = "LastPage", permissions = new[] { "ZZ50.Access" } }))
            .EnsureSuccessStatusCode();
    }

    private static async Task<Guid> UserIdAsync(HttpClient api, string name) =>
        (await api.GetFromJsonAsync<JsonElement>(Users + "?userName=" + name)).GetProperty("items")[0].GetProperty("id").GetGuid();

    [Fact]
    public async Task Another_instance_observes_union_and_revocation_without_redis()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Roles");
        using var api = (await fixture.LoginAsync()).Api;
        using var replica = await fixture.ReplicaAsync(api);
        var reader = await UserIdAsync(api, "reader");
        async Task Assign(params string[] names)
        {
            (await api.PutAsJsonAsync($"{Users}/{reader}/roles", new { roles = names })).EnsureSuccessStatusCode();
        }
        async Task Create(string name, params string[] permissions)
        {
            (await api.PostAsJsonAsync(Roles, new { name, permissions })).EnsureSuccessStatusCode();
        }
        await Create("Entry", "IAM.Access", "IAM.Roles");
        await Create("Manage", "IAM.Users");
        // An independent administrator establishes the initial union. The reader can still narrow it.
        using var issuer = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        (await issuer.PutAsJsonAsync($"{Users}/{reader}/roles",
            new { roles = new[] { "Reader", "Manage", "Entry", "Entry" } })).EnsureSuccessStatusCode();
        await Assign("Manage", "Entry");
        Assert.Equal(HttpStatusCode.OK, (await replica.GetAsync(Users)).StatusCode);
        await Assign("Entry");
        Assert.Equal(HttpStatusCode.Forbidden, (await replica.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await replica.GetAsync(Roles)).StatusCode);
        var entry = (await api.GetFromJsonAsync<Role[]>(Roles))!.Single(r => r.Name == "Entry");
        (await api.PutAsJsonAsync($"{Roles}/{entry.Id}", new { permissions = new[] { "IAM.Roles" } }))
            .EnsureSuccessStatusCode();
        // The same bearer still has its OpenID scopes but now lacks application access.
        Assert.Equal(HttpStatusCode.Forbidden, (await replica.GetAsync(Roles)).StatusCode);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Contains(logs, x => x.Action == "AccessDenied" && x.UserId == reader &&
                x.ClientId == "IAM" && !string.IsNullOrWhiteSpace(x.CorrelationId));
            Assert.Contains(logs, x => x.Action == "RolePermissionsChanged" && x.UserName == "reader");
        });
    }

    [Theory]
    [InlineData("passwordless")]
    [InlineData("locked")]
    [InlineData("disabled")]
    public async Task Unavailable_substitute_cannot_replace_the_last_administratorAsync(string reason)
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Roles");
        using var api = (await fixture.LoginAsync()).Api;
        var original = await UserIdAsync(api, "admin");
        var backup = Guid.NewGuid();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            var user = new IdentityUser(backup, "backup", "backup@example.org");
            var result = reason == "passwordless" ? await services.Users.CreateAsync(user)
                : await services.Users.CreateAsync(user, fixture.Password);
            Assert.True(result.Succeeded);
            if (reason == "locked")
            {
                Assert.True((await services.Users.SetLockoutEnabledAsync(user, true)).Succeeded);
                Assert.True((await services.Users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddHours(1))).Succeeded);
            }
        });
        using var operatorApi = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        (await operatorApi.PutAsJsonAsync($"{Users}/{backup}/roles", new { roles = new[] { "系统管理员" } }))
            .EnsureSuccessStatusCode();
        if (reason == "disabled")
            (await api.PutAsJsonAsync($"{Users}/{backup}/active", new { isActive = false })).EnsureSuccessStatusCode();

        var path = $"{Users}/{original}";
        foreach (var response in new[]
        {
            await api.PutAsJsonAsync(path + "/roles", new { roles = Array.Empty<string>() }),
            await api.PutAsJsonAsync(path + "/active", new { isActive = false }),
            await api.DeleteAsync(path)
        })
        {
            Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
            var error = await response.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("Nexus.Iam:LastAdministrator", error.GetProperty("code").GetString());
        }
        var page = await api.GetFromJsonAsync<JsonElement>(Users + "?userName=admin");
        var survivor = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.True(survivor.GetProperty("isActive").GetBoolean());
        Assert.Contains("系统管理员", survivor.GetProperty("roles").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task Repeating_bootstrap_preserves_the_administrator_handoverAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var original = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        var first = await UserIdAsync(original, "admin");
        var second = await UserIdAsync(original, "reader");
        (await original.PutAsJsonAsync($"{Users}/{second}/roles", new { roles = new[] { "系统管理员" } }))
            .EnsureSuccessStatusCode();

        using var successor = (await fixture.LoginAsync()).Api;
        (await successor.PutAsJsonAsync($"{Users}/{first}/roles", new { roles = Array.Empty<string>() }))
            .EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await original.GetAsync(Roles)).StatusCode);
        (await successor.DeleteAsync($"{Users}/{first}")).EnsureSuccessStatusCode();

        await Nexus.DbMigrator.Bootstrap.RunAsync(fixture.Settings);
        var page = await successor.GetFromJsonAsync<JsonElement>(Users);
        var remaining = Assert.Single(page.GetProperty("items").EnumerateArray());
        Assert.Equal(second, remaining.GetProperty("id").GetGuid());
        Assert.Contains("系统管理员", remaining.GetProperty("roles").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task Concurrent_membership_removals_leave_an_effective_administrator_and_an_audit_trail()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users", "IAM.Roles");
        using var api = (await fixture.LoginAsync()).Api;
        using var replica = await fixture.ReplicaAsync(api);
        var password = "Ab1!" + Guid.NewGuid();
        (await api.PostAsJsonAsync(Users, new { userName = "backup", name = "Backup", password }))
            .EnsureSuccessStatusCode();
        var first = await UserIdAsync(api, "admin");
        var second = await UserIdAsync(api, "backup");
        Task<HttpResponseMessage> Set(HttpClient client, Guid id, params string[] roles) =>
            client.PutAsJsonAsync($"{Users}/{id}/roles", new { roles });
        Assert.Equal(HttpStatusCode.BadRequest, (await Set(api, second, "Unknown")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Set(api, second, "系统管理员")).StatusCode);
        var adminPassword = "New!" + Guid.NewGuid();
        using var operatorApi = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: adminPassword)).Api;
        (await Set(operatorApi, second, "系统管理员")).EnsureSuccessStatusCode();
        var outcomes = await Task.WhenAll(Set(api, first), Set(replica, second));
        Assert.Equal(new[] { 204, 409 }, outcomes.Select(r => (int)r.StatusCode).Order());
        var page = await api.GetFromJsonAsync<JsonElement>(Users);
        var survivor = Assert.Single(page.GetProperty("items").EnumerateArray(), item => item.GetProperty("isActive").GetBoolean()
            && item.GetProperty("roles").EnumerateArray().Any(role => role.GetString() == "系统管理员"));
        using var manager = survivor.GetProperty("id").GetGuid() == first
            ? (await fixture.LoginAsync("admin", adminPassword)).Api
            : (await fixture.LoginAsync("backup", password)).Api;
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(Users)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await manager.GetAsync(Roles)).StatusCode);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Single(logs, x => x.Action == "UserRolesChanged" && x.UserName == "reader");
            Assert.Single(logs, x => x.Action == "UserRolesChanged" && x.UserName == "admin");
        });
    }

    [Fact]
    public async Task Effective_grants_require_access_to_the_requested_application()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Applications", "File.Workbench");
        using var api = (await fixture.LoginAsync()).Api;
        (await api.PostAsJsonAsync("/api/iam/applications",
            new { code = "Desk", name = "Desk", home = "https://desk.example.org/", enabled = true }))
            .EnsureSuccessStatusCode();

        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var reader = (await services.Users.FindByNameAsync("reader"))!;
            Assert.Equal(["IAM.Access", "IAM.Applications"],
                (await services.Access.PermissionsAsync(reader.Id, "IAM")).Order());
            Assert.Empty(await services.Access.PermissionsAsync(reader.Id, "File"));
        });

        await fixture.GrantAsync("File.Access", "Desk.Access");
        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var reader = (await services.Users.FindByNameAsync("reader"))!;
            Assert.Equal(["File.Access", "File.Workbench"],
                (await services.Access.PermissionsAsync(reader.Id, "File")).Order());
            Assert.Equal("Desk.Access", Assert.Single(await services.Access.PermissionsAsync(reader.Id, "Desk")));
        });
    }

    [Fact]
    public async Task Direct_service_calls_require_operation_permissions()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var reader = (await services.Users.FindByNameAsync("reader"))!;
            using var actor = services.Principals
                .Change(new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(
                    [new(Volo.Abp.Security.Claims.AbpClaimTypes.UserId, reader.Id.ToString())], "Test")));
            var users = services.UserService;
            var roles = services.RoleService;
            var apps = services.RegistrationService;
            await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() => users.ForceLogoutAsync(reader.Id, default));
            await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() => users.AssignRolesAsync(reader.Id, new AssignUserRolesInput([])));
            await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() => roles.DeleteAsync(Guid.NewGuid()));
            await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() => apps.RotateAsync("iam-web", default));
        });
    }

    [Theory]
    [InlineData("IAM.Users", "IAM.Roles")]
    [InlineData("IAM.Roles", "IAM.Users")]
    public async Task Assignment_requires_both_permissions_at_both_boundariesAsync(string first, string second)
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync(first);
        using var api = (await fixture.LoginAsync()).Api;
        var id = Guid.NewGuid();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, async services =>
        {
            Assert.True((await services.Users.CreateAsync(new IdentityUser(id, "assignee", "assignee@example.org"))).Succeeded);
        });

        Task AssignAsync(string[] roles) => Inspection.RunAsync<ManagementFixture>(fixture.Settings, async services =>
        {
            var reader = (await services.Users.FindByNameAsync("reader"))!;
            using var actor = services.Principals.Change(new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    [new(Volo.Abp.Security.Claims.AbpClaimTypes.UserId, reader.Id.ToString())], "Test")));
            await services.UserService.AssignRolesAsync(id, new AssignUserRolesInput(roles));
        });
        Task<HttpResponseMessage> AssignHttpAsync() =>
            api.PutAsJsonAsync($"{Users}/{id}/roles", new { roles = new[] { "Reader" } });

        Assert.Equal(HttpStatusCode.Forbidden, (await AssignHttpAsync()).StatusCode);
        await Assert.ThrowsAsync<Volo.Abp.Authorization.AbpAuthorizationException>(() => AssignAsync(["Reader"]));
        await fixture.GrantAsync(second);
        Assert.Equal(HttpStatusCode.NoContent, (await AssignHttpAsync()).StatusCode);
        await AssignAsync([]);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var events = await services.Logs.GetListAsync();
            Assert.Equal(2, events.Count(e => e.Action == "UserRolesChanged"));
            Assert.Empty(await services.Users.GetRolesAsync((await services.Users.FindByIdAsync(id.ToString()))!));
        });
    }

    private class Role
    {
        private readonly Guid _id;
        private readonly string _name;
        private readonly string[] _permissions;

        public Role(Guid id, string name, string[] permissions)
        {
            _id = id;
            _name = name;
            _permissions = permissions;
        }

        public Guid Id
        {
            get { return _id; }
        }

        public string Name
        {
            get { return _name; }
        }

        public string[] Permissions
        {
            get { return _permissions; }
        }
    }
}
