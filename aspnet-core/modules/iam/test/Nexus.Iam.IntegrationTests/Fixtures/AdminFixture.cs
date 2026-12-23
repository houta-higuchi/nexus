using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Iam.HttpApi.Host;
using OpenIddict.Server;
using Testcontainers.PostgreSql;
using Volo.Abp.PermissionManagement;
using Xunit;
using AuthHost = Nexus.AuthServer.AuthServer;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class AdminFixture : IAsyncDisposable
{
    public AdminFixture()
    {
    }

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    public readonly string Password = "Ab!" + Guid.NewGuid();
    private readonly List<WebApplication> hosts = new List<WebApplication>();
    private readonly IConfiguration _settings = new ConfigurationBuilder().AddInMemoryCollection().Build();

    public IConfiguration Settings
    {
        get { return _settings; }
    }

    public async Task StartAsync(TimeProvider? time = null)
    {
        await database.StartAsync();
        Settings["ConnectionStrings:Default"] = database.GetConnectionString();
        Settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        Settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            Settings[code + ":Home"] = $"https://{code}.example.org/";
            Settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await DbBootstrap.RunAsync(Settings);
        await LoginFixture.CreateReaderAsync(Settings, Password);
        var auth = await AuthHost.CreateAsync(["--environment=Testing"], Settings, web => web.UseTestServer()
            .ConfigureServices(s => s.AddSingleton(time ?? TimeProvider.System)));
        hosts.Add(auth);
        await auth.StartAsync();
        await StartApiAsync(auth);
    }

    public async Task<HttpClient> ReplicaAsync(HttpClient original)
    {
        await StartApiAsync(hosts[0]);
        var client = hosts.Last().GetTestClient();
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private async Task StartApiAsync(WebApplication auth)
    {
        var api = await IamHost.CreateAsync(["--environment=Testing"], Settings, web =>
            web.UseTestServer().ConfigureServices(s => s.AddHttpClient("Issuer")
                .ConfigurePrimaryHttpMessageHandler(() => auth.GetTestServer().CreateHandler())));
        hosts.Add(api);
        await api.StartAsync();
    }

    public Task GrantAsync(params string[] permissions) => Inspection.RunAsync<IdentityFixture>(Settings, services =>
        services.Permissions.SeedAsync("R", "Reader", permissions));

    public HttpClient Api() => hosts[1].GetTestClient();

    public async Task<(HttpClient Api, string Refresh)> LoginAsync(string userName = "reader", string? secret = null,
        string clientId = "iam-web", string? clientSecret = null, string callback = "https://iam.example.org/bff/callback")
    {
        using var client = Auth();
        var path = $"/connect/authorize?response_type=code&scope=openid%20offline_access&state=abc&nonce=test&code_challenge_method=S256&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&client_id={clientId}&redirect_uri={callback}";
        var context = await client.GetAsync("/auth/context?returnUrl=" + Uri.EscapeDataString(path));
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("Cookie", context.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());
        var login = await client.PostAsJsonAsync("/auth/login", new { userName, password = secret ?? Password, returnUrl = path });
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var code = QueryHelpers.ParseQuery((await client.GetAsync(path)).Headers.Location!.Query)["code"].Single()!;
        var tokens = await client.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = clientId, ["client_secret"] = clientSecret ?? Settings["IAM:Secret"]!,
            ["code"] = code, ["redirect_uri"] = callback,
            ["grant_type"] = "authorization_code", ["code_verifier"] = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk"
        }));
        tokens.EnsureSuccessStatusCode();
        var body = await tokens.Content.ReadFromJsonAsync<JsonElement>();
        var api = Api();
        api.DefaultRequestHeaders.Authorization = new("Bearer", body.GetProperty("access_token").GetString());
        return (api, body.GetProperty("refresh_token").GetString()!);
    }

    public async Task<HttpClient> AuthReplicaAsync()
    {
        var keys = hosts[0].Services.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;
        var replica = await AuthHost.CreateAsync(["--environment=Testing"], Settings, web =>
            web.UseTestServer().ConfigureServices(s => s.Configure<OpenIddictServerOptions>(options =>
            {
                foreach (var key in keys.EncryptionCredentials) options.EncryptionCredentials.Add(key);
                foreach (var key in keys.SigningCredentials) options.SigningCredentials.Add(key);
            })));
        hosts.Add(replica);
        await replica.StartAsync();
        var client = replica.GetTestClient();
        client.BaseAddress = new Uri(Settings["Issuer"]!);
        return client;
    }

    public HttpClient Auth()
    {
        var client = hosts[0].GetTestClient();
        client.BaseAddress = new Uri(Settings["Issuer"]!);
        return client;
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in hosts.AsEnumerable().Reverse())
        {
            await host.StopAsync();
            await host.DisposeAsync();
        }
        await database.DisposeAsync();
    }
}
