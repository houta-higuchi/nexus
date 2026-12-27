using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.HttpApi.Host;
using Nexus.File.Worker;
using Nexus.File.Permissions;
using Nexus.Iam.Authorization;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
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

    public AdminFixture Identity { get { return iam; } }
    public IConfiguration Settings { get { return hosts.Settings; } }
    private WebApplication site = null!;

    public async Task<HttpClient> SignInAsync(string user)
    {
        using var auth = iam.Auth();
        await iam.LoginSessionAsync(auth, user, clientId: "file-web",
            callback: new Uri(Gateway.BaseAddress!, "bff/callback").AbsoluteUri);
        var browser = site.GetTestClient();
        browser.BaseAddress = Gateway.BaseAddress;
        browser.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(browser, auth, "file-web"));
        browser.DefaultRequestHeaders.Add("Origin", browser.BaseAddress!.GetLeftPart(UriPartial.Authority));
        browser.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
        return browser;
    }

    public HttpClient Admin { get { return admin; } }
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

    internal Action<IServiceCollection>? ConfigureIam;

    public Task StartAsync(params string[] features) => StartAsync(false, features);

    public async Task StartAsync(bool rehearsal, params string[] features)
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
        var codes = actions.Append("View").ToList();
        if (rehearsal)
        {
            codes.AddRange(["Upload", "Workbench", "Download", "TaskStatus"]);
            void Route(string operation, string method, string path, string feature)
            {
                apis.Add(new
                {
                    code = operation, name = operation, operation,
                    mode = "feature", subjects = new[] { "user" }, enabled = true, uses = Array.Empty<object>(),
                    linkedFeatures = feature, routes = new[] { new { method, path } }
                });
            }
            Route("File.Upload.Upload", "POST", "/api/file/files", "Upload");
            Route("File.Upload.Create", "POST", "/api/file/uploads", "Upload");
            Route("File.Upload.Get", "GET", "/api/file/uploads/{uploadId:guid}", "Upload");
            Route("File.Upload.Find", "GET", "/api/file/uploads/by-request/{requestId}", "Upload");
            Route("File.Upload.Correct", "PATCH", "/api/file/uploads/{uploadId:guid}/metadata", "Upload");
            Route("File.Upload.Cancel", "DELETE", "/api/file/uploads/{uploadId:guid}", "Upload");
            Route("File.Upload.UploadPart", "PUT", "/api/file/uploads/{uploadId:guid}/parts/{partNumber:int}", "Upload");
            Route("File.Upload.Complete", "POST", "/api/file/uploads/{uploadId:guid}/complete", "Upload");
            Route("File.FileTask.Get", "GET", "/api/file/tasks/{id:guid}", "TaskStatus");
            Route("File.File.List", "GET", "/api/file/files", "View");
            Route("File.File.Get", "GET", "/api/file/files/{fileId:guid}", "View");
            Route("File.Version.Download", "GET", "/api/file/files/{fileId:guid}/download", "Download");
            Route("File.Version.DownloadVersion", "GET", "/api/file/files/{fileId:guid}/versions/{versionId:guid}/download", "Download");
            Route("File.Workbench", "GET", "/bff/user/workbench", "Workbench");
        }
        await iam.StartAsync(configureApi: ConfigureIam);
        admin = (await iam.LoginAsync("admin", iam.Settings["AdminPassword"], newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(iam, "release", "Batch", "File");
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/Batch/manifest", new
        {
            schemaVersion = "1.0", moduleVersion = "1.0.0", baseRevision = "0", resources = Array.Empty<object>(),
            features = codes.Select(code => new { code, name = code }), apis
        })).EnsureSuccessStatusCode();
        await iam.GrantAsync("File.Access");
        role = await ReaderAsync(admin);
        await GrantAsync(features);
        if (rehearsal) await iam.GrantAsync("File.Workbench");
        await hosts.StartRedisAsync();
        await hosts.StartPostgreSqlAsync();
        settings["ConnectionStrings:File"] = settings["ConnectionStrings:Default"];
        settings["File:DiskRoot"] = root.FullName;
        settings["Nacos:Enabled"] = "false";
        settings["Issuer"] = iam.Settings["Issuer"];
        await DbMigrator.Bootstrap.RunAsync(settings, "file");
        await DeployAsync("r1");
    }

    public async Task<GrantReport> CompareAsync()
    {
        var user = (await gateway.GetFromJsonAsync<JsonElement>("/bff/user")).GetProperty("userId").GetGuid();
        using var scope = iam.Routes().ServiceProvider.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<GrantComparison>()
            .CompareAsync(user, "File", "Batch", 1, CancellationToken.None);
    }

    public async Task PublishCutoverAsync(string version, string baseline)
    {
        root.CreateSubdirectory(".nexus-file-cutover");
        using var publisher = ManifestTests.Publisher(iam, "cutover", "FileCutover", "File");
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/FileCutover/manifest", new
        {
            schemaVersion = "1.0", moduleVersion = version, baseRevision = baseline,
            resources = Array.Empty<object>(), features = Array.Empty<object>(), apis = Array.Empty<object>()
        })).EnsureSuccessStatusCode();
    }

    internal bool SessionUnavailable;

    private sealed class SessionFault : DelegatingHandler
    {
        private readonly FileAuthorizationFixture _site;

        public SessionFault(FileAuthorizationFixture site) : base(site.iam.IssuerHandler())
        {
            _site = site;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
            _site.SessionUnavailable && request.RequestUri?.AbsolutePath == "/auth/session"
                ? Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.ServiceUnavailable))
                : base.SendAsync(request, ct);
    }

    internal Func<Task>? AfterQaDecision;
    private Action<JsonNode>? damageDecision;
    public Action<JsonNode>? DamageDecision { get { return damageDecision; } set { damageDecision = value; } }

    private sealed class DecisionFault : DelegatingHandler
    {
        private readonly FileAuthorizationFixture site;

        public DecisionFault(FileAuthorizationFixture site)
        {
            this.site = site;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var response = await base.SendAsync(request, ct);
            if (response.IsSuccessStatusCode && request.RequestUri?.AbsolutePath == "/authorization/v1/file-qa-decisions" &&
                site.AfterQaDecision is { } after)
            {
                site.AfterQaDecision = null;
                await after();
            }
            if (site.DamageDecision is { } damage && response.IsSuccessStatusCode &&
                request.RequestUri?.AbsolutePath is "/authorization/v1/file-version-decisions" or "/authorization/v1/file-qa-decisions")
            {
                var body = (await response.Content.ReadFromJsonAsync<JsonNode>(ct))!;
                damage(body);
                response.Content.Dispose();
                response.Content = JsonContent.Create(body);
            }
            return response;
        }
    }

    public async Task DeployAsync(string? revision, IFileReadGrants? grants = null, bool anonymous = false)
    {
        var deployment = hosts.Settings.AsEnumerable().Where(pair => revision != null ||
            !pair.Key.StartsWith("File:Authorization", StringComparison.OrdinalIgnoreCase) &&
            pair.Key != "File:GatewayCredential");
        var settings = new ConfigurationBuilder().AddInMemoryCollection(deployment).Build();
        settings["File:AllowAnonymousUpload"] = anonymous.ToString();
        if (revision != null) settings["File:Authorization:Revision"] = revision;
        target = await FileHost.CreateAsync(["--environment=Testing"], settings, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                if (grants != null) s.AddSingleton(grants);
                s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(() => new SessionFault(this));
                s.AddHttpClient("FileAuthorization").ConfigurePrimaryHttpMessageHandler(iam.ApiHandler)
                    .AddHttpMessageHandler(() => new DecisionFault(this));
            }));
        await hosts.StartHostAsync(target);
        settings["Site"] = "File";
        settings["File:Api"] = "https://api.file.example.org/";
        var config = new ConfigurationBuilder().AddConfiguration(iam.Settings).AddConfiguration(settings).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = new SessionFault(this));
                s.AddSingleton<IForwarderHttpClientFactory>(this);
            }));
        await hosts.StartHostAsync(app);
        site = app;
        using var auth = iam.Auth();
        await iam.LoginSessionAsync(auth, "reader");
        gateway?.Dispose();
        gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        gateway.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(gateway, auth, "file-web"));
        gateway.DefaultRequestHeaders.Add("Origin", gateway.BaseAddress.GetLeftPart(UriPartial.Authority));
        gateway.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
    }

    public async Task<HttpClient> MachineGatewayAsync(string revision)
    {
        var key = Executor("versionsIndexGateway", "gateway");
        iam.Settings["Authorization:MachineExecutors:versionsIndexGateway:UserHttp"] = null;
        iam.Settings["Authorization:MachineExecutors:versionsIndexGateway:ClientId"] = "version-index";
        var config = new ConfigurationBuilder().AddConfiguration(iam.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Site"] = "File", ["File:Home"] = "https://index.example.org/",
                ["File:Api"] = "https://api.file.example.org/", ["File:MachineAuthority"] = "https://iam.example.org/",
                ["File:GatewayCredential"] = key, ["File:Authorization:Revision"] = revision
            }).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s => s.AddSingleton<IForwarderHttpClientFactory>(this)));
        await hosts.StartHostAsync(app);
        var client = app.GetTestClient();
        client.BaseAddress = new Uri(config["File:Home"]!);
        return client;
    }

    public void ObserveLogs(ILoggerProvider logs)
    {
        site.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
        target.Services.GetRequiredService<ILoggerFactory>().AddProvider(logs);
    }

    public IServiceScope FileScope() => target.Services.CreateScope();

    public HttpClient Auth() => iam.Auth();

    public void RemoveServiceExecutor()
    {
        iam.Settings["Authorization:MachineExecutors:service:Sha256"] = null;
    }

    public HttpClient Anonymous() => target.GetTestClient();

    public HttpClient AnonymousGateway()
    {
        var client = site.GetTestClient();
        client.BaseAddress = Gateway.BaseAddress;
        client.DefaultRequestHeaders.Add("Origin", client.BaseAddress!.GetLeftPart(UriPartial.Authority));
        client.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
        return client;
    }

    public async Task<HttpClient> DirectAsync(string userName = "reader")
    {
        using var login = (await iam.LoginAsync(userName, clientId: "file-web", clientSecret: iam.Settings["File:Secret"],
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

    public async Task<string[]> FileStateAsync()
    {
        await using var database = new NpgsqlConnection(Settings["ConnectionStrings:File"]);
        await database.OpenAsync();
        var state = new List<string>();
        foreach (var table in new[] { "StorageInstances", "UploadSessions", "UploadRequests", "UploadParts",
                     "Files", "FileVersions", "FileTasks", "Blobs", "FileOperationLogs" })
        {
            await using var query = new NpgsqlCommand($"SELECT row_to_json(t)::text FROM \"{table}\" t ORDER BY 1", database);
            await using var rows = await query.ExecuteReaderAsync();
            while (await rows.ReadAsync())
                state.Add(table + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(rows.GetString(0)))));
        }
        foreach (var path in Directory.EnumerateFiles(root.FullName, "*", SearchOption.AllDirectories).Order())
            state.Add(Path.GetRelativePath(root.FullName, path) + Convert.ToHexString(SHA256.HashData(await System.IO.File.ReadAllBytesAsync(path))));
        return state.ToArray();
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
