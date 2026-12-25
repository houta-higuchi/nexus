using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi.Host;
using Nexus.File.Worker;
using Microsoft.Extensions.Hosting;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Yarp.ReverseProxy.Forwarder;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed class FileAuthorizationFixture : IAsyncDisposable, IForwarderHttpClientFactory
{
    private readonly AdminFixture iam = new AdminFixture();
    private readonly TestEnvironment hosts = new TestEnvironment();
    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("file-authorization-");
    private WebApplication target = null!;
    private HttpClient gateway = null!;
    private HttpClient admin = null!;
    private Guid role;
    private int arrivals;

    public FileAuthorizationFixture()
    {
    }

    public HttpClient Gateway { get { return gateway; } }
    public int Arrivals { get { return arrivals; } }

    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
        new HttpMessageInvoker(context.ClusterId == "authorization" ? iam.ApiHandler() :
            target.GetTestServer().CreateHandler(_ => Interlocked.Increment(ref arrivals)));

    private string Executor(string name, string stage, string? task = null)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:{name}:";
        iam.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        iam.Settings[prefix + "Stage"] = stage;
        iam.Settings[prefix + "Application"] = "File";
        if (task == null) iam.Settings[prefix + "UserHttp"] = "true";
        else
        {
            iam.Settings[prefix + "TaskApi"] = "Run." + task;
            iam.Settings[prefix + (stage == "task" ? "Source" : "Worker")] = (stage == "task" ? "submit" : "worker") + task;
        }
        return key;
    }

    public Task GrantAsync(params string[] features) => PermitAsync(admin, role, "File", features);

    public async Task StartAsync(params string[] features)
    {
        var settings = hosts.Settings;
        settings["File:Authorization:Authority"] = "https://iam.example.org/";
        settings["File:Authorization:Revision"] = "r1";
        settings["File:GatewayCredential"] = Executor("gateway", "gateway");
        settings["File:Authorization:Service"] = Executor("service", "service");
        string[] actions = ["Move", "Delete"];
        var apis = new List<object>();
        foreach (var action in actions)
        {
            settings["File:Authorization:Submit:" + action] = Executor("submit" + action, "service", action);
            settings["File:Authorization:Worker:" + action] = Executor("worker" + action, "task", action);
            apis.Add(new
            {
                code = "Batch." + action, name = action, operation = "Batch." + action,
                mode = "feature", subjects = new[] { "user" }, enabled = true, uses = Array.Empty<object>(),
                linkedFeatures = action, routes = new[] { new { method = "POST", path = "/api/file/tasks/batch",
                    selector = new { source = "json", name = "operation", value = action, maxBytes = 65536 } } }
            });
            apis.Add(new
            {
                code = "Run." + action, name = action, operation = "Run." + action, entryKind = "task",
                mode = "feature", subjects = new[] { "user" }, enabled = true, uses = Array.Empty<object>(),
                linkedFeatures = action, routes = Array.Empty<object>()
            });
        }
        await iam.StartAsync();
        admin = (await iam.LoginAsync("admin", iam.Settings["AdminPassword"], newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(iam, "release", "Batch", "File");
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/Batch/manifest", new
        {
            schemaVersion = "1.0", moduleVersion = "1.0.0", baseRevision = "0", resources = Array.Empty<object>(),
            features = actions.Append("View").Select(code => new { code, name = code }), apis
        })).EnsureSuccessStatusCode();
        await iam.GrantAsync("File.Access");
        role = await ReaderAsync(admin);
        await GrantAsync(features);
        await hosts.StartRedisAsync();
        await hosts.StartPostgreSqlAsync();
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["File:DiskRoot"] = root.FullName;
        settings["Nacos:Enabled"] = "false";
        settings["Issuer"] = iam.Settings["Issuer"];
        await DbMigrator.Bootstrap.RunAsync(settings, "file");
        target = await FileHost.CreateAsync(["--environment=Testing"], settings, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => iam.IssuerHandler());
                s.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(iam.ApiHandler);
            }));
        await hosts.StartHostAsync(target);
        settings["Site"] = "File";
        settings["File:Api"] = "https://api.file.example.org/";
        var config = new ConfigurationBuilder().AddConfiguration(iam.Settings).AddConfiguration(settings).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = iam.IssuerHandler());
                s.AddSingleton<IForwarderHttpClientFactory>(this);
            }));
        await hosts.StartHostAsync(app);
        using var auth = iam.Auth();
        await iam.LoginSessionAsync(auth, "reader");
        gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        gateway.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(gateway, auth, "file-web"));
        gateway.DefaultRequestHeaders.Add("Origin", gateway.BaseAddress.GetLeftPart(UriPartial.Authority));
        gateway.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
    }

    public async Task<HttpClient> DirectAsync()
    {
        using var login = (await iam.LoginAsync(clientId: "file-web", clientSecret: iam.Settings["File:Secret"],
            callback: new Uri(Gateway.BaseAddress!, "bff/callback").AbsoluteUri)).Api;
        var client = target.GetTestClient();
        client.DefaultRequestHeaders.Authorization = login.DefaultRequestHeaders.Authorization;
        return client;
    }

    public async Task<IHost> StartWorkerAsync(Action<IServiceCollection> configure)
    {
        hosts.Settings["File:Worker:Groups:BatchFiles"] = "1";
        hosts.Settings["File:Worker:BatchFiles:BatchSize"] = "1";
        hosts.Settings["File:Worker:PollMilliseconds"] = "100";
        var worker = await FileWorker.CreateAsync([], hosts.Settings, configure: services =>
        {
            services.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(iam.ApiHandler);
            configure(services);
        });
        await worker.StartAsync();
        return worker;
    }

    public async Task<Npgsql.NpgsqlConnection> LockFileAsync(Guid id)
    {
        var db = new Npgsql.NpgsqlConnection(hosts.Settings["ConnectionStrings:File"]);
        await db.OpenAsync();
        await using var command = new Npgsql.NpgsqlCommand(
            """BEGIN; SELECT FROM "Files" WHERE "Id" = @id FOR UPDATE""", db);
        command.Parameters.AddWithValue("id", id);
        await command.ExecuteNonQueryAsync();
        return db;
    }

    public async ValueTask DisposeAsync()
    {
        gateway?.Dispose();
        admin?.Dispose();
        await hosts.DisposeAsync();
        await iam.DisposeAsync();
        root.Delete(true);
    }
}
