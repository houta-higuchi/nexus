using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Integration.TestBase.Fixtures;
using Yarp.ReverseProxy.Forwarder;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Machines;

public sealed class MachineIdentityTests
{
    private const string Machines = "/api/iam/machines";

    public MachineIdentityTests()
    {
    }

    [Fact]
    public async Task Machine_roles_require_an_explicit_subject_and_cannot_bind_user_only_scopes()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Goods", "IAM");
        var manifest = await System.IO.File.ReadAllTextAsync(
            Path.Combine(AppContext.BaseDirectory, "TestData", "product-manifest.json"));
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Goods/manifest",
            JsonSerializer.Deserialize<JsonElement>(manifest))).EnsureSuccessStatusCode();
        var role = await ReaderAsync(admin);
        var path = $"/api/iam/roles/{role}/features/IAM";
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        Task<HttpResponseMessage> SaveAsync(string scope) => admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Product.View" }, machineSubjects = new[] { "service" },
            scopes = new Dictionary<string, string> { ["Product.View/Product.List/Product/Read/List"] = scope }
        });
        Assert.Equal(HttpStatusCode.BadRequest, (await SaveAsync("self")).StatusCode);
        (await SaveAsync("all")).EnsureSuccessStatusCode();
        var state = await admin.GetFromJsonAsync<JsonElement>(path);
        Assert.Equal("service", Assert.Single(state.GetProperty("machineSubjects").EnumerateArray()).GetString());
    }

    internal static async Task<Guid> ReaderAsync(HttpClient admin) =>
        (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
            .Single(r => r.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();

    [Fact]
    public async Task Only_the_bound_client_can_request_tokens_for_approved_target_applications()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var reader = (await fixture.LoginAsync()).Api;
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync(Machines)).StatusCode);
        var role = await ReaderAsync(admin);
        Task<HttpResponseMessage> RegisterAsync(string clientId, string kind, params Guid[] roleIds) =>
            admin.PostAsJsonAsync(Machines, new { clientId, name = "同步", kind, roleIds, application = "IAM", enabled = true });
        Assert.Empty((await admin.GetFromJsonAsync<JsonElement>(Machines + "/roles")).GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync("sync", "service", role)).StatusCode);
        await PermitAsync(admin, role, "IAM");
        var option = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(Machines + "/roles")).GetProperty("items").EnumerateArray().ToArray());
        Assert.Equal(role, option.GetProperty("id").GetGuid());
        Assert.Equal("service", Assert.Single(option.GetProperty("machineSubjects").EnumerateArray()).GetString());
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync("sync", "external", role)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await RegisterAsync("iam-web", "service", role)).StatusCode);
        var secret = await SecretAsync(await RegisterAsync("sync", "service", role));
        var other = await SecretAsync(await RegisterAsync("other", "service"));
        var page = await admin.GetFromJsonAsync<JsonElement>(Machines);
        Assert.Equal(2, page.GetProperty("total").GetInt32());
        Assert.DoesNotContain(secret, page.GetRawText());
        var machine = page.GetProperty("items").EnumerateArray().Single(m => m.GetProperty("clientId").GetString() == "sync");
        var id = machine.GetProperty("id").GetGuid();
        var clients = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/clients");
        Assert.DoesNotContain(clients!, c => c.GetProperty("clientId").GetString() == "sync");
        using var auth = fixture.Auth();
        Assert.False((await TokenAsync(auth, "other", other, "IAM")).IsSuccessStatusCode);
        Assert.False((await TokenAsync(auth, "sync", other, "IAM")).IsSuccessStatusCode);
        Assert.False((await TokenAsync(auth, "iam-web", fixture.Settings["IAM:Secret"]!, "IAM")).IsSuccessStatusCode);
        Assert.False((await TokenAsync(auth, "sync", secret, "File")).IsSuccessStatusCode);
        await fixture.GrantAsync("File.Access");
        await PermitAsync(admin, role, "File");
        foreach (var target in new[] { "IAM", "File" })
        {
            var token = await AccessTokenAsync(auth, "sync", secret, target);
            auth.DefaultRequestHeaders.Authorization = new("Bearer", token);
            Assert.Equal(HttpStatusCode.Unauthorized, (await auth.GetAsync("/auth/session?application=" + target)).StatusCode);
            var proof = await auth.GetFromJsonAsync<JsonElement>("/auth/session?machine=true&application=" + target);
            Assert.Equal(id, proof.GetProperty("machineId").GetGuid());
            Assert.Equal("sync", proof.GetProperty("clientId").GetString());
            Assert.Equal(HttpStatusCode.Unauthorized,
                (await auth.GetAsync("/auth/session?machine=true&application=" + (target == "File" ? "IAM" : "File"))).StatusCode);
            auth.DefaultRequestHeaders.Authorization = null;
        }
        (await admin.PutAsJsonAsync($"{Machines}/{id}", new
        {
            version = machine.GetProperty("version").GetInt64(), roleIds = new[] { role }, enabled = false
        })).EnsureSuccessStatusCode();
        Assert.False((await TokenAsync(auth, "sync", secret, "IAM")).IsSuccessStatusCode);
    }

    internal static async Task PermitAsync(HttpClient admin, Guid role, string application, params string[] features)
    {
        var path = $"/api/iam/roles/{role}/features/{application}";
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString();
        (await admin.PutAsJsonAsync(path, new { revision, features, machineSubjects = new[] { "service" } }))
            .EnsureSuccessStatusCode();
    }

    internal static async Task<string> SecretAsync(HttpResponseMessage response) =>
        (await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>()).GetProperty("secret").GetString()!;

    private static Task<HttpResponseMessage> TokenAsync(HttpClient auth, string clientId, string secret, string audience) =>
        auth.PostAsync("/connect/token", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials", ["client_id"] = clientId, ["client_secret"] = secret,
            ["target_application"] = audience
        }));

    internal static async Task<string> AccessTokenAsync(HttpClient auth, string clientId, string secret, string audience)
    {
        var response = await TokenAsync(auth, clientId, secret, audience);
        var tokens = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.True(response.IsSuccessStatusCode, tokens.TryGetProperty("error_description", out var reason)
            ? reason.GetString() : response.StatusCode.ToString());
        Assert.False(tokens.TryGetProperty("refresh_token", out _));
        return tokens.GetProperty("access_token").GetString()!;
    }

    [Fact]
    public async Task Gateway_and_target_verify_the_machine_again_for_every_independent_sync()
    {
        await using var fixture = new AdminFixture();
        string Executor(string stage)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var prefix = $"Authorization:MachineExecutors:{stage}:";
            fixture.Settings[prefix + "Application"] = "File";
            fixture.Settings[prefix + "Stage"] = stage;
            fixture.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            return token;
        }
        var gatewayCredential = Executor("gateway");
        var serviceCredential = Executor("service");
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Sync", "File");
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0",
             "features":[{"code":"Sync.Run","name":"同步"}],"resources":[],
             "apis":[{"code":"Sync.Start","name":"开始同步","operation":"Sync.Start",
               "mode":"service","subjects":["service"],"enabled":true,"uses":[],
               "linkedFeatures":"Sync.Run","routes":[{"method":"POST","path":"/api/sync"}]},
              {"code":"Only.User","name":"人工复核","operation":"Only.User",
               "mode":"feature","subjects":["user"],"enabled":true,"uses":[],
               "linkedFeatures":"Sync.Run","routes":[{"method":"POST","path":"/api/manual"}]}]}
            """);
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/Sync/manifest", manifest))
            .EnsureSuccessStatusCode();
        await fixture.GrantAsync("File.Access");
        var role = await ReaderAsync(admin);
        await PermitAsync(admin, role, "IAM");
        await PermitAsync(admin, role, "File", "Sync.Run");
        var secret = await SecretAsync(await admin.PostAsJsonAsync(Machines, new
        {
            name = "同步作业", clientId = "sync", kind = "service", application = "IAM", enabled = true, roleIds = new[] { role }
        }));
        var machine = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(Machines)).GetProperty("items").EnumerateArray());
        var id = machine.GetProperty("id").GetGuid();
        using var auth = fixture.Auth();
        var token = await AccessTokenAsync(auth, "sync", secret, "File");
        var wrong = await AccessTokenAsync(auth, "sync", secret, "IAM");

        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var target = builder.Build();
        var requests = 0;
        var completed = 0;
        using var authority = fixture.Api();
        authority.BaseAddress = new Uri("https://iam.example.org/");
        target.MapPost("/api/sync", async (HttpContext context) =>
        {
            requests++;
            Assert.False(context.Request.Headers.ContainsKey("X-Nexus-Subject-Proof"));
            Assert.False(context.Request.Headers.ContainsKey("X-Nexus-Upstream-Proof"));
            Assert.False(context.Request.Headers.ContainsKey("X-Nexus-Delegation-Proof"));
            Assert.False(context.Request.Headers.ContainsKey("X-Nexus-Record-Id"));
            var proof = System.Net.Http.Headers.AuthenticationHeaderValue.Parse(context.Request.Headers.Authorization!).Parameter!;
            var result = await Nexus.HttpClients.Authorization.MachineAuthorization.AuthorizeAsync(
                authority, serviceCredential, proof, "File", "Sync.Start", "Sync.Start", "r1", context.RequestAborted);
            if (result == 200) completed++;
            return Results.StatusCode(result);
        });
        await hosts.StartHostAsync(target);
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings).AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Site"] = "File", ["File:Home"] = "https://sync.example.org/", ["File:Api"] = "https://file.example.org/",
                ["File:MachineAuthority"] = "https://iam.example.org/", ["File:GatewayCredential"] = gatewayCredential
            }).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
                s.AddSingleton<IForwarderHttpClientFactory>(new Services(fixture, target))));
        await hosts.StartHostAsync(app);
        using var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        gateway.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", token);
        gateway.DefaultRequestHeaders.Add("X-Nexus-Upstream-Proof", "forged-user");
        gateway.DefaultRequestHeaders.Add("X-Nexus-Delegation-Proof", "forged-chain");
        gateway.DefaultRequestHeaders.Add("X-Nexus-Record-Id", Guid.NewGuid().ToString("D"));
        Task<HttpResponseMessage> SyncAsync() => gateway.PostAsync("/api/sync", null);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SyncAsync()).StatusCode);
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", wrong);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SyncAsync()).StatusCode);
        gateway.DefaultRequestHeaders.Authorization = admin.DefaultRequestHeaders.Authorization;
        Assert.Equal(HttpStatusCode.Unauthorized, (await SyncAsync()).StatusCode);
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync("/api/manual", null)).StatusCode);
        Assert.Equal(0, requests);
        (await SyncAsync()).EnsureSuccessStatusCode();
        Assert.Equal(1, completed);
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, e => e.GetProperty("action").GetString() == "MachineAllowed" &&
            e.GetProperty("actor").GetString() == $"machine:{id:D}" && e.GetProperty("target").GetString() == "Sync.Start");
        Assert.DoesNotContain(token, JsonSerializer.Serialize(audit));
        var version = machine.GetProperty("version").GetInt64();
        async Task ChangeAsync(bool enabled, params Guid[] roleIds)
        {
            (await admin.PutAsJsonAsync($"{Machines}/{id}", new { version, enabled, roleIds })).EnsureSuccessStatusCode();
            version++;
        }
        using var direct = target.GetTestClient();
        direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
        await ChangeAsync(true);
        Assert.Equal(HttpStatusCode.Forbidden, (await SyncAsync()).StatusCode);
        Assert.Equal(1, requests);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsync("/api/sync", null)).StatusCode);
        await ChangeAsync(true, role);
        (await SyncAsync()).EnsureSuccessStatusCode();
        await ChangeAsync(false, role);
        Assert.Equal(HttpStatusCode.Forbidden, (await SyncAsync()).StatusCode);
        Assert.Equal(3, requests);
        Assert.Equal(2, completed);
    }

    internal sealed class Services : IForwarderHttpClientFactory
    {
        private readonly AdminFixture fixture;
        private readonly WebApplication app;

        public Services(AdminFixture fixture, WebApplication app)
        {
            this.fixture = fixture;
            this.app = app;
        }

        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
            new HttpMessageInvoker(context.ClusterId == "authorization" ? fixture.ApiHandler() : app.GetTestServer().CreateHandler());
    }
}
