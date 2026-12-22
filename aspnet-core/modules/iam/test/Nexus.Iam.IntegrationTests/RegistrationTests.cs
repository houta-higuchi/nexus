using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

public class RegistrationTests
{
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
        Assert.Equal(409, (int)(await api.PostAsJsonAsync(Apps, App)).StatusCode);
        var list = await api.GetFromJsonAsync<JsonElement>(Apps);
        var desk = list.EnumerateArray().Single(a => a.GetProperty("code").GetString() == "Desk");
        Assert.Equal("/icons/desk.svg", desk.GetProperty("icon").GetString());
        Assert.Equal(403, (int)(await api.GetAsync(Clients)).StatusCode);
    }

    private const string Callback = "https://desk.example.org/bff/callback";
    private record Client(string ClientId, string Application = "Desk", string Name = "Web",
        string Callback = RegistrationTests.Callback, string Logout = "https://desk.example.org/",
        string Scope = "openid offline_access", bool Enabled = true);

    [Fact]
    public async Task Register_only_exact_confidential_clients_and_issue_secret_once()
    {
        await using var env = new AdminFixture();
        await env.StartAsync();
        await env.GrantAsync("IAM.Applications", "IAM.Clients", "Desk.Access");
        var (api, _) = await env.LoginAsync();
        (await api.PostAsJsonAsync(Apps, App)).EnsureSuccessStatusCode();
        var client = new Client("desk-bff");
        foreach (var invalid in new[] { client with { Name = "" }, client with { Application = "Unknown" },
            client with { Callback = "https://*.example.org/bff/callback" }, client with { Logout = "https://external.org/" },
            client with { Scope = "openid offline_access admin" }, client with { Scope = "" } })
            Assert.Equal(400, (int)(await api.PostAsJsonAsync(Clients, invalid)).StatusCode);
        var response = await api.PostAsJsonAsync(Clients, client);
        response.EnsureSuccessStatusCode();
        Assert.True(response.Headers.CacheControl!.NoStore);
        var original = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;
        Assert.DoesNotContain(original, await api.GetStringAsync(Clients));
        Assert.Equal(409, (int)(await api.PostAsJsonAsync(Clients, client)).StatusCode);
        Assert.Equal(400, (int)(await api.PutAsJsonAsync(Clients + "/desk-bff", client with { Application = "File" })).StatusCode);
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
        (await api.PutAsJsonAsync(Clients + "/desk-one", first with { Enabled = false })).EnsureSuccessStatusCode();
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
        await BootstrapTests.InspectAsync(env.Settings, async services =>
        {
            var logs = await services.GetRequiredService<IIdentitySecurityLogRepository>().GetListAsync(maxResultCount: 100);
            Assert.Contains(logs, l => l.Action == "ClientSecretRotated" && l.ClientId == "Desk");
            Assert.Contains(logs, l => l.Action == "ClientUpdated");
            Assert.Contains(logs, l => l.Action == "ApplicationUpdated");
            Assert.All(denials, id => Assert.Contains(logs, l =>
                l.Action == "AccessDenied" && l.ClientId == "Desk" && l.CorrelationId == id));
            foreach (var secret in new[] { old, fresh, other }) Assert.DoesNotContain(secret, JsonSerializer.Serialize(logs));
        });
    }

    [Fact]
    public async Task Third_site_accepts_only_configured_host()
    {
        await using var redis = new Testcontainers.Redis.RedisBuilder().WithImage("redis:7-alpine").Build();
        await redis.StartAsync();
        var config = new ConfigurationBuilder().AddInMemoryCollection().Build();
        config["Site"] = "Desk";
        config["Desk:Home"] = "https://desk.example.org/";
        config["Desk:ClientId"] = "desk-one";
        config["Desk:Secret"] = Guid.NewGuid().ToString();
        config["Issuer"] = "https://issuer.example.org/";
        config["ConnectionStrings:Redis"] = redis.GetConnectionString();
        await using var app = WebGateway.Create(["--environment=Testing"], config, web => web.UseTestServer());
        await app.StartAsync();
        using var http = app.GetTestClient();
        Assert.Equal(400, (int)(await http.GetAsync("https://other.example.org/bff/user")).StatusCode);
        Assert.Equal(401, (int)(await http.GetAsync("https://desk.example.org/bff/user")).StatusCode);
    }
}
