using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.Identity;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Registration;

public class RegistrationTests
{
    public RegistrationTests()
    {
    }

    const string Apps = "/api/iam/applications";
    const string Clients = "/api/iam/clients";
    static readonly object App = new { code = "Desk", name = "测试", home = "https://desk.example.org/", icon = "/icons/desk.svg", enabled = true };

    [Fact]
    public async Task Register_and_edit_business_application()
    {
        await using var env = new AdminFixture();
        await env.StartAsync();
        var (api, _) = await env.LoginAsync();
        Assert.Equal(403, (int)(await api.PostAsJsonAsync(Apps, App)).StatusCode);
        await env.GrantAsync("IAM.Applications");
        (await api.PostAsJsonAsync(Apps, App)).EnsureSuccessStatusCode();
        using var duplicate = await api.PostAsJsonAsync(Apps, App);
        Assert.Equal(409, (int)duplicate.StatusCode);
        var error = await duplicate.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("Nexus.Iam:DuplicateIdentifier", error.GetProperty("code").GetString());
        Assert.Equal("标识已存在", error.GetProperty("message").GetString());
        Assert.Equal(400, (int)(await api.GetAsync(Apps + "?page=40000001")).StatusCode);
        var missingEnabled = new { code = "Desk", name = "测试", home = "https://desk.example.org/" };
        Assert.Equal(400, (int)(await api.PutAsJsonAsync(Apps + "/Desk", missingEnabled)).StatusCode);
        var list = await api.GetFromJsonAsync<JsonElement>(Apps);
        var desk = list.EnumerateArray().Single(a => a.GetProperty("code").GetString() == "Desk");
        Assert.Equal("/icons/desk.svg", desk.GetProperty("icon").GetString());
        Assert.Equal(new[] { "code", "enabled", "home", "icon", "name" },
            desk.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(403, (int)(await api.GetAsync(Clients)).StatusCode);
    }

    private const string Callback = "https://desk.example.org/bff/callback";
    private class Client
    {
        private readonly string _clientId;
        private readonly string _application;
        private readonly string _name;
        private readonly string _callback;
        private readonly string _logout;
        private readonly string _scope;
        private readonly bool _enabled;

        public Client(
            string clientId,
            string application = "Desk",
            string name = "Web",
            string callback = RegistrationTests.Callback,
            string logout = "https://desk.example.org/",
            string scope = "openid offline_access",
            bool enabled = true)
        {
            _clientId = clientId;
            _application = application;
            _name = name;
            _callback = callback;
            _logout = logout;
            _scope = scope;
            _enabled = enabled;
        }

        public string ClientId
        {
            get { return _clientId; }
        }

        public string Application
        {
            get { return _application; }
        }

        public string Name
        {
            get { return _name; }
        }

        public string Callback
        {
            get { return _callback; }
        }

        public string Logout
        {
            get { return _logout; }
        }

        public string Scope
        {
            get { return _scope; }
        }

        public bool Enabled
        {
            get { return _enabled; }
        }
    }

    [Fact]
    public async Task Register_only_exact_confidential_clients_and_issue_secret_once()
    {
        await using var env = new AdminFixture();
        await env.StartAsync();
        await env.GrantAsync("IAM.Applications", "IAM.Clients", "Desk.Access");
        var (api, _) = await env.LoginAsync();
        (await api.PostAsJsonAsync(Apps, App)).EnsureSuccessStatusCode();
        var client = new Client("desk-bff");
        foreach (var invalid in new[] { new Client(client.ClientId, name: ""), new Client(client.ClientId, application: "Unknown"),
            new Client(client.ClientId, callback: "https://*.example.org/bff/callback"), new Client(client.ClientId, logout: "https://external.org/"),
            new Client(client.ClientId, scope: "openid offline_access admin"), new Client(client.ClientId, scope: "") })
            Assert.Equal(400, (int)(await api.PostAsJsonAsync(Clients, invalid)).StatusCode);
        var response = await api.PostAsJsonAsync(Clients, client);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);
        var original = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        Assert.DoesNotContain(original, await api.GetStringAsync(Clients));
        Assert.Equal(409, (int)(await api.PostAsJsonAsync(Clients, client)).StatusCode);
        Assert.Equal(400, (int)(await api.PutAsJsonAsync(Clients + "/desk-bff", new Client(client.ClientId, application: "File"))).StatusCode);
        await env.LoginAsync(clientId: client.ClientId, clientSecret: original, callback: Callback);
    }

    [Fact]
    public async Task Rotate_then_disable_one_client_and_then_entire_application()
    {
        await using var env = new AdminFixture();
        await env.StartAsync();
        await env.GrantAsync("IAM.Applications", "IAM.Clients", "Desk.Access");
        var (api, _) = await env.LoginAsync();
        (await api.PostAsJsonAsync(Apps, App)).EnsureSuccessStatusCode();
        var first = new Client("desk-one");
        var second = new Client("desk-two");

        async Task<string> Secret(Task<HttpResponseMessage> request)
        {
            var response = (await request).EnsureSuccessStatusCode();
            return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        }
        var old = await Secret(api.PostAsJsonAsync(Clients, first));
        var other = await Secret(api.PostAsJsonAsync(Clients, second));
        await env.LoginAsync(clientId: first.ClientId, clientSecret: old, callback: Callback);
        var fresh = await Secret(api.PostAsync(Clients + "/desk-one/rotate", null));
        Assert.NotEqual(old, fresh);
        Assert.DoesNotContain(fresh, await api.GetStringAsync(Clients));
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            env.LoginAsync(clientId: first.ClientId, clientSecret: old, callback: Callback));
        Assert.Contains((int)failure.StatusCode!, new[] { 400, 401 });
        var (one, refresh) = await env.LoginAsync(clientId: first.ClientId, clientSecret: fresh, callback: Callback);
        var (two, _) = await env.LoginAsync(clientId: second.ClientId, clientSecret: other, callback: Callback);
        using var auth = env.Auth();
        var denials = new List<string>();
        async Task<int> Status(HttpClient session)
        {
            auth.DefaultRequestHeaders.Authorization = session.DefaultRequestHeaders.Authorization;
            using var response = await auth.GetAsync("/auth/session?application=Desk");
            if ((int)response.StatusCode == 403)
                denials.Add(response.Headers.GetValues("X-Correlation-Id").Single());
            return (int)response.StatusCode;
        }
        var context = "/auth/context?returnUrl=" + Uri.EscapeDataString(
            "/connect/authorize?client_id=desk-one&redirect_uri=" + Callback);
        Assert.Equal("/icons/desk.svg", (await auth.GetFromJsonAsync<JsonElement>(context)).GetProperty("icon").GetString());
        Assert.Equal(200, await Status(one));
        (await api.PutAsJsonAsync(Clients + "/desk-one", new Client(first.ClientId, enabled: false))).EnsureSuccessStatusCode();
        Assert.Equal(403, await Status(one));
        Assert.Equal(400, (int)(await auth.GetAsync(context)).StatusCode);
        Assert.Equal(200, await Status(two));
        auth.DefaultRequestHeaders.Authorization = null;
        var denied = await auth.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string,string>
        {
            ["client_id"] = first.ClientId, ["client_secret"] = fresh, ["grant_type"] = "refresh_token",
            ["refresh_token"] = refresh
        }));
        Assert.Equal(400, (int)denied.StatusCode);
        (await api.PutAsJsonAsync(Clients + "/desk-one", first)).EnsureSuccessStatusCode();
        await env.LoginAsync(clientId: first.ClientId, clientSecret: fresh, callback: Callback);
        (await api.PutAsJsonAsync(Apps + "/Desk", new { code = "Desk", name = "测试", home = "https://desk.example.org/", enabled = false })).EnsureSuccessStatusCode();
        Assert.Equal(403, await Status(one));
        Assert.Equal(403, await Status(two));
        var disabled = await auth.GetAsync(context);
        Assert.Equal(400, (int)disabled.StatusCode);
        Assert.Equal("应用不可用", await disabled.Content.ReadFromJsonAsync<string>());
        await Inspection.RunAsync<AuditFixture>(env.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            Assert.Contains(logs, l => l.Action == "ClientSecretRotated" && l.ClientId == "Desk");
            Assert.Contains(logs, l => l.Action == "ClientUpdated");
            Assert.Contains(logs, l => l.Action == "ApplicationUpdated");
            Assert.All(denials, id => Assert.Contains(logs, l =>
                l.Action == "AccessDenied" && l.ClientId == "Desk" && l.CorrelationId == id));
            foreach (var secret in new[] { old, fresh, other }) Assert.DoesNotContain(secret, JsonSerializer.Serialize(logs));
        });
    }

    [Fact]
    public async Task Platform_administrator_needs_an_explicit_grant_to_enter_deskAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        (await api.PostAsJsonAsync(Apps, App)).EnsureSuccessStatusCode();
        var client = new Client("desk-one");
        using var registration = await api.PostAsJsonAsync(Clients, client);
        registration.EnsureSuccessStatusCode();
        var users = await api.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader");
        var id = Assert.Single(users.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid();

        async Task AssignAsync(params string[] roles) =>
            (await api.PutAsJsonAsync($"/api/iam/users/{id}/roles", new { roles })).EnsureSuccessStatusCode();

        await AssignAsync("系统管理员");
        using var auth = fixture.Auth();
        await fixture.LoginSessionAsync(auth, "reader");
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var config = environment.Settings;
        config["Site"] = "Desk";
        config["Desk:Home"] = client.Logout;
        config["Desk:ClientId"] = client.ClientId;
        config["Desk:Secret"] = (await registration.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString();
        config["Issuer"] = fixture.Settings["Issuer"];
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(services => services.ConfigureAll<OpenIdConnectOptions>(
                options => options.BackchannelHttpHandler = fixture.IssuerHandler())));
        await environment.StartHostAsync(app);
        using var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(client.Logout);
        using var challenge = await gateway.GetAsync("/bff/login?returnUrl=/workspace");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        using var denied = await auth.GetAsync(challenge.Headers.Location);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);

        (await api.PostAsJsonAsync("/api/iam/roles", new { name = "DeskUser", permissions = new[] { "Desk.Access" } }))
            .EnsureSuccessStatusCode();
        await AssignAsync("系统管理员", "DeskUser");
        var cookie = await GatewayLogin.SignInAsync(gateway, auth, client.ClientId);
        gateway.DefaultRequestHeaders.Add("Cookie", cookie);
        var user = await gateway.GetFromJsonAsync<JsonElement>("/bff/user");
        Assert.Equal(["Desk.Access"], user.GetProperty("permissions").Deserialize<string[]>()!);
    }

    [Fact]
    public async Task Third_site_accepts_only_configured_host()
    {
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var config = environment.Settings;
        config["Site"] = "Desk";
        config["Desk:Home"] = "https://desk.example.org/";
        config["Desk:ClientId"] = "desk-one";
        config["Desk:Secret"] = Guid.NewGuid().ToString();
        config["Issuer"] = "https://issuer.example.org/";
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var http = app.GetTestClient();
        Assert.Equal(400, (int)(await http.GetAsync("https://other.example.org/bff/user")).StatusCode);
        Assert.Equal(401, (int)(await http.GetAsync("https://desk.example.org/bff/user")).StatusCode);
    }
}
