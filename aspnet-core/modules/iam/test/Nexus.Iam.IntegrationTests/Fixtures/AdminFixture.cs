using System.Net.Http.Json;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Nexus.Iam.HttpApi.Host;
using Nexus.Integration.TestBase.Fixtures;
using OpenIddict.Server;
using Volo.Abp.PermissionManagement;
using Xunit;
using AuthHost = Nexus.AuthServer.AuthServer;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class AdminFixture : IAsyncDisposable
{
    public AdminFixture()
    {
    }

    private readonly TestEnvironment _environment = new TestEnvironment();
    public readonly string Password = "Ab!" + Guid.NewGuid();
    private WebApplication _auth = null!;
    private WebApplication _api = null!;

    public IConfiguration Settings
    {
        get { return _environment.Settings; }
    }

    public async Task StartAsync(TimeProvider? time = null, IConfiguration? authOverrides = null,
        HttpMessageHandler? logout = null, Action<IServiceCollection>? configureApi = null)
    {
        await _environment.StartPostgreSqlAsync(IamDatabase.InitializeAsync);
        await LoginFixture.CreateReaderAsync(Settings, Password);
        var authSettings = authOverrides == null ? Settings :
            new ConfigurationBuilder().AddConfiguration(Settings).AddConfiguration(authOverrides).Build();
        _auth = await AuthHost.CreateAsync(["--environment=Testing"], authSettings, web => web.UseTestServer()
            .ConfigureServices(s =>
            {
                s.AddSingleton(time ?? TimeProvider.System);
                if (logout != null)
                    s.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("logout", options =>
                        options.HttpMessageHandlerBuilderActions.Add(builder => builder.PrimaryHandler = logout));
            }));
        await _environment.StartHostAsync(_auth);
        _api = await StartApiAsync(configureApi);
    }

    public async Task<HttpClient> ReplicaAsync(HttpClient original, Action<IServiceCollection>? configureApi = null)
    {
        var replica = await StartApiAsync(configureApi);
        var client = replica.GetTestClient();
        client.DefaultRequestHeaders.Authorization = original.DefaultRequestHeaders.Authorization;
        return client;
    }

    private async Task<WebApplication> StartApiAsync(Action<IServiceCollection>? configure = null)
    {
        var api = await IamHost.CreateAsync(["--environment=Testing"], Settings, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => _auth.GetTestServer().CreateHandler());
                configure?.Invoke(s);
            }));
        await _environment.StartHostAsync(api);
        return api;
    }

    public Task GrantAsync(params string[] permissions) => Inspection.RunAsync<IdentityFixture>(Settings, services =>
        services.Permissions.SeedAsync("R", "Reader", permissions));

    internal IEndpointRouteBuilder Routes() => _api;

    public IEnumerable<RouteEndpoint> ApiEndpoints() =>
        ((IEndpointRouteBuilder)_api).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>();

    public HttpMessageHandler ApiHandler() => _api.GetTestServer().CreateHandler();

    public HttpClient Api() => _api.GetTestClient();

    public HttpMessageHandler IssuerHandler(X509Certificate2? peer = null) =>
        _auth.GetTestServer().CreateHandler(context =>
        {
            if (context.Request.Path == "/auth/session") context.Connection.ClientCertificate = peer;
        });

    public async Task<(HttpClient Api, string Refresh)> LoginAsync(string userName = "reader", string? secret = null,
        string clientId = "iam-web", string? clientSecret = null, string callback = "https://iam.example.org/bff/callback",
        string? newPassword = null)
    {
        using var client = Auth();
        var path = await LoginSessionAsync(client, userName, secret, clientId, callback, newPassword);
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

    public async Task<string> LoginSessionAsync(HttpClient client, string userName, string? secret = null,
        string clientId = "iam-web", string callback = "https://iam.example.org/bff/callback",
        string? newPassword = null)
    {
        var path = $"/connect/authorize?response_type=code&scope=openid%20offline_access&state=abc&nonce=test&code_challenge_method=S256&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&client_id={clientId}&redirect_uri={callback}";
        var context = await client.GetAsync("/auth/context?returnUrl=" + Uri.EscapeDataString(path));
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        var csrf = context.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        client.DefaultRequestHeaders.Add("Cookie", csrf);
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());
        var login = await client.PostAsJsonAsync("/auth/login", new { userName, password = secret ?? Password, newPassword, returnUrl = path });
        login.EnsureSuccessStatusCode();
        client.DefaultRequestHeaders.Remove("Cookie");
        client.DefaultRequestHeaders.Add("Cookie", csrf + "; " + login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        client.DefaultRequestHeaders.Remove("X-CSRF-TOKEN");
        return path;
    }

    public async Task<HttpClient> AuthReplicaAsync()
    {
        var keys = _auth.Services.GetRequiredService<IOptionsMonitor<OpenIddictServerOptions>>().CurrentValue;
        var replica = await AuthHost.CreateAsync(["--environment=Testing"], Settings, web =>
            web.UseTestServer().ConfigureServices(s => s.Configure<OpenIddictServerOptions>(options =>
            {
                foreach (var key in keys.EncryptionCredentials) options.EncryptionCredentials.Add(key);
                foreach (var key in keys.SigningCredentials) options.SigningCredentials.Add(key);
            })));
        await _environment.StartHostAsync(replica);
        var client = replica.GetTestClient();
        client.BaseAddress = new Uri(Settings["Issuer"]!);
        return client;
    }

    public HttpClient Auth()
    {
        var client = _auth.GetTestClient();
        client.BaseAddress = new Uri(Settings["Issuer"]!);
        return client;
    }

    public ValueTask DisposeAsync() => _environment.DisposeAsync();
}
