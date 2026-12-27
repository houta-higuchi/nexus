using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using Xunit;
using Yarp.ReverseProxy.Forwarder;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture : IAsyncDisposable, IForwarderHttpClientFactory
{
    private readonly BrowserFixture site = new BrowserFixture();
    private readonly TestEnvironment gateway = new TestEnvironment();
    private readonly ConcurrentDictionary<string, int> arrivals = new ConcurrentDictionary<string, int>();
    private readonly ConcurrentDictionary<string, AuthenticationHeaderValue> proofs =
        new ConcurrentDictionary<string, AuthenticationHeaderValue>();
    private readonly string application;
    private readonly string module;
    private readonly string home;
    private readonly string host;
    private readonly string root;
    private IBrowserContext admin = null!;
    private string roleFeatures = null!;
    private string service = null!;
    private Process? node;
    private volatile string? latest;
    public volatile string? ExtraDecisionField;

    public AiBrowserFixture(string application, string module)
    {
        if (application is not ("Assistant" or "AiAdmin")) throw new ArgumentException(nameof(application));
        this.application = application;
        this.module = module;
        host = application.ToLowerInvariant() + ".test";
        home = $"https://{host}:{BrowserFixture.Port()}/";
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(directory.FullName, "apps"))) directory = directory.Parent!;
        root = directory.FullName;
    }

    public string Home { get { return home; } }
    public Task<IBrowserContext> NewContextAsync() => site.NewContextAsync();

    private async Task<IPage> AuthenticateAsync(IBrowserContext context, string name, string password)
    {
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync(name);
        await page.Locator("#password").FillAsync(password);
        await page.Locator("#password").PressAsync("Enter");
        if (name == "admin")
        {
            await page.GetByLabel("新密码").FillAsync("Z!" + Guid.NewGuid());
            await page.GetByLabel("新密码").PressAsync("Enter");
        }
        await page.WaitForURLAsync(site.Home + "#/workspace");
        return page;
    }

    public Task<IPage> LoginToIamAsync(IBrowserContext context, string name) =>
        AuthenticateAsync(context, name, site.Password);

    public async Task<IPage> LoginAsync(IBrowserContext context, string name)
    {
        var page = await LoginToIamAsync(context, name);
        await page.RunAndWaitForResponseAsync(() => page.GotoAsync(home),
            response => application == "Assistant" ? response.Url == home + "bff/user" && response.Status == 200
                : response.Url == home + "api/ai-admin/tools" && response.Status != 401);
        return page;
    }

    private async Task<JsonElement> AdminAsync(string path, string method = "GET", object? data = null)
    {
        var response = await admin.APIRequest.FetchAsync(site.Home + "api/iam/" + path, new()
        {
            Method = method, DataObject = data,
            Headers = new Dictionary<string, string> { ["Origin"] = site.Home.TrimEnd('/'), ["X-Nexus-CSRF"] = "1" }
        });
        Assert.True(response.Ok, $"{method} {path} returned {response.Status}");
        return response.Status == 204 ? default : (await response.JsonAsync())!.Value;
    }

    public async Task GrantAsync(params string[] features)
    {
        var revision = (await AdminAsync(roleFeatures)).GetProperty("revision").GetString();
        await AdminAsync(roleFeatures, "PUT", new { revision, features });
    }

    private string Credential(string stage)
    {
        var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = stage == "publish" ? "Authorization:Publishers:ai:" : $"Authorization:MachineExecutors:ai{stage}:";
        site.Settings[prefix + "Application"] = application;
        site.Settings[prefix + (stage == "publish" ? "TokenHash" : "Sha256")] =
            Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
        if (stage == "publish") site.Settings[prefix + "Module"] = module;
        else
        {
            site.Settings[prefix + "Stage"] = stage;
            site.Settings[prefix + "UserHttp"] = "true";
        }
        return key;
    }

    private Func<Guid, string, Task<object>>? configureScope;
    private string[] scopeEntries = [];
    private TimeProvider? scopeClock;

    private static string ScopeExecutor(IConfiguration settings, string name, string app, string stage,
        string group, string? profile, string[] operations)
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var section = settings.GetSection("Authorization:MachineExecutors:" + name);
        section["Application"] = app;
        section["Stage"] = stage;
        section["Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        if (profile != null) section[group + "Profile"] = profile;
        for (var i = 0; i < operations.Length; i++) section["Operations:" + i] = operations[i];
        return token;
    }

    public Task StartScopeAsync(string[] entries, Func<Guid, string, Task<object>> configure, TimeProvider? clock = null)
    {
        if (module is not ("Attachment" or "Statistics")) throw new InvalidOperationException();
        configureScope = configure;
        scopeEntries = entries;
        scopeClock = clock;
        return StartAsync();
    }

    public async Task StartAsync(params string[] features)
    {
        var release = Credential("publish");
        var precheck = Credential("gateway");
        var executor = configureScope == null ? Credential("service") : null;
        var files = module == "FileQa";
        var includeFile = files || configureScope != null;
        if (includeFile) PrepareFileGateway();
        if (waiting) site.Settings["Authorization:FileQa:Verification:Origin"] = $"https://localhost:{verificationPort}/";
        await site.StartAsync(includeApi: true, seedReader: false, includeFile: includeFile);
        admin = await site.NewContextAsync();
        await AuthenticateAsync(admin, "admin", site.Settings["AdminPassword"]!);
        await AdminAsync("applications", "POST", new { code = application, name = application, home, enabled = true });
        var clientId = application.ToLowerInvariant() + "-web";
        var registration = await AdminAsync("clients", "POST", new
        {
            clientId, name = application, application, enabled = true,
            callback = home + "bff/callback", logout = home, scope = "openid offline_access"
        });
        var authority = site.Settings["IAM:Api"]!;
        using var publisher = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(authority) };
        publisher.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", release);
        var history = application == "Assistant" && module == "History";
        var manifestPath = configureScope != null
            ? Path.Combine(AppContext.BaseDirectory, "TestData", module.ToLowerInvariant() + ".json")
            : files ? Path.Combine(AppContext.BaseDirectory, "TestData", "file-qa.json") : history
            ? Path.Combine(AppContext.BaseDirectory, "TestData", "assistant-history.json")
            : Path.Combine(root, "docs", "ai", "assistant", application + ".json");
        var manifest = JsonSerializer.Deserialize<JsonElement>(await System.IO.File.ReadAllTextAsync(manifestPath));
        if (configureScope != null) manifest = Enabled(manifest, "0", scopeEntries);
        if (files) manifest = Enabled(manifest, "0", ["FileQa.Read", "FileQa.Redeem", "FileQa.Issue", .. AnswerEntries, .. waiting ? new[] { "FileQa.VerifyTask" } : Array.Empty<string>()]);
        var catalog = $"applications/{application}/modules/{module}/manifest";
        (await publisher.PutAsJsonAsync("authorization/v1/" + catalog, manifest)).EnsureSuccessStatusCode();
        var active = await AdminAsync(catalog);
        Assert.True(JsonElement.DeepEquals(manifest, active.GetProperty("manifest")));
        Assert.Empty(active.GetProperty("overrides").EnumerateObject());
        var revision = active.GetProperty("revision").GetString()!;
        var permissions = includeFile ? new[] { "IAM.Access", "File.Access", "Assistant.Access" }
            : new[] { "IAM.Access", application + ".Access" };
        await AdminAsync("roles", "POST", new { name = "Member", permissions });
        if (application == "AiAdmin")
        {
            await AdminAsync("applications", "POST", new
            {
                code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
            });
            await AdminAsync("roles", "POST", new
            {
                name = "AssistantUser", permissions = new[] { "IAM.Access", "Assistant.Access" }
            });
            await AdminAsync("roles", "POST", new { name = "Visitor", permissions });
        }
        var role = (await AdminAsync("roles")).EnumerateArray().Single(row => row.GetProperty("name").GetString() == "Member");
        roleFeatures = "roles/" + role.GetProperty("id") + "/features/" + application;
        if (features.Length > 0) await GrantAsync(features);
        var assignments = new Dictionary<string, string> { ["alice"] = "Member", ["bob"] = "Member" };
        if (application == "AiAdmin")
        {
            assignments["bob"] = "Visitor";
            assignments["carol"] = "AssistantUser";
        }
        foreach (var (userName, assigned) in assignments)
        {
            await AdminAsync("users", "POST", new { userName, name = userName, password = site.Password });
            var users = await AdminAsync("users?userName=" + userName);
            var id = Assert.Single(users.GetProperty("items").EnumerateArray()).GetProperty("id");
            await AdminAsync("users/" + id + "/roles", "PUT", new { roles = new[] { assigned } });
        }
        string? database = null;
        if (history || includeFile)
        {
            await gateway.StartPostgreSqlAsync();
            var db = new NpgsqlConnectionStringBuilder(gateway.Settings["ConnectionStrings:Default"]);
            database = new UriBuilder("postgresql", db.Host!, db.Port, db.Database)
            {
                UserName = db.Username, Password = db.Password
            }.Uri.AbsoluteUri;
        }
        var launch = files ? await PrepareLaunchAsync(role.GetProperty("id").GetGuid(), database!) : null;
        if (files) revision = AssistantRevision;
        if (configureScope != null)
        {
            Assert.Equal("r1", revision);
            await PublishAsync("Batch", "0", null);
            await PublishAsync("FileCutover", "r1", null);
            fileEnvironment = new TestEnvironment();
            await fileEnvironment.StartPostgreSqlAsync();
            var file = fileEnvironment.Settings;
            file["File:Authorization:Authority"] = authority;
            file["File:Authorization:Revision"] = ScopeFileRevision;
            file["File:Authorization:Service"] = site.Settings["File:Authorization:Service"];
            service = await StartServiceAsync(await configureScope(role.GetProperty("id").GetGuid(), database!));
        }
        else service = await StartServiceAsync(assistantSettings = new
        {
            application, module, database, issuer = site.Settings["Issuer"], authority, credential = executor, revision, launch
        });
        if (waiting) Assert.Equal(site.Settings["Authorization:FileQa:Verification:Origin"], service);
        if (includeFile) await StartFileAsync();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Assistant:Authorization:PrivateAttachments"] = module == "Attachment" ? "true" : null,
            ["Site"] = application, ["Issuer"] = site.Settings["Issuer"],
            ["ConnectionStrings:Redis"] = site.Settings["ConnectionStrings:Redis"],
            [application + ":Home"] = home, [application + ":ClientId"] = clientId,
            [application + ":Secret"] = registration.GetProperty("secret").GetString(),
            [application + ":Api"] = service, [application + ":Authorization:Authority"] = authority,
            [application + ":Authorization:Revision"] = revision, [application + ":GatewayCredential"] = precheck
        }).Build();
        var dist = Path.Combine(root, "apps", application == "Assistant" ? "ai-assistant" : "ai-admin", "dist");
        var app = await GatewayHost.CreateAsync(["--environment=Testing", "--urls=" + home.Replace(host, "127.0.0.1"),
            "--webroot=" + dist], config, web => web.ConfigureServices(services =>
            {
                services.AddSingleton<IForwarderHttpClientFactory>(this);
                services.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = BrowserFixture.LocalHandler());
            }));
        await gateway.StartHostAsync(app);
    }

    private async Task<string> StartServiceAsync(object settings)
    {
        var trust = Path.GetTempFileName();
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            var certificates = store.Certificates.Cast<X509Certificate2>().Where(c =>
                c.Subject == "CN=localhost" && c.Extensions.Any(e => e.Oid?.Value == "1.3.6.1.4.1.311.84.1.1"));
            await System.IO.File.WriteAllTextAsync(trust, string.Join("\n", certificates.Select(c => c.ExportCertificatePem())));
            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var names = new SubjectAlternativeNameBuilder();
            names.AddDnsName("localhost");
            request.CertificateExtensions.Add(names.Build());
            var now = DateTimeOffset.UtcNow;
            using var certificate = request.CreateSelfSigned(now.AddMinutes(-1), now.AddHours(1));
            var script = configureScope == null ? "iam" : module.ToLowerInvariant();
            var start = new ProcessStartInfo("node", $"services/ai-api/test/{script}-host.mjs")
            {
                WorkingDirectory = Path.Combine(root, "nodejs"),
                RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false
            };
            start.Environment["NODE_EXTRA_CA_CERTS"] = trust;
            node = Process.Start(start)!;
            await node.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new
            {
                settings, key = key.ExportPkcs8PrivateKeyPem(), cert = certificate.ExportCertificatePem()
            }));
            node.StandardInput.Close();
            var port = await node.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(60));
            Assert.True(int.TryParse(port, out var number) && number is > 0 and < 65536);
            return $"https://localhost:{number}/";
        }
        finally
        {
            System.IO.File.Delete(trust);
        }
    }

    private sealed class Capture : DelegatingHandler
    {
        private readonly AiBrowserFixture fixture;

        private readonly bool authorization;

        public Capture(AiBrowserFixture fixture, bool authorization) : base(BrowserFixture.LocalHandler())
        {
            this.fixture = fixture;
            this.authorization = authorization;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            if (authorization)
            {
                if (request.Headers.TryGetValues("X-Nexus-Subject-Proof", out var proof))
                    fixture.latest = proof.Single();
                var response = await base.SendAsync(request, ct);
                if (fixture.ExtraDecisionField is { } field && response.IsSuccessStatusCode &&
                    request.RequestUri!.AbsolutePath == "/authorization/v1/decisions")
                {
                    using var original = response.Content;
                    var decision = await original.ReadFromJsonAsync<JsonObject>(ct);
                    decision![field] = "unexpected";
                    response.Content = JsonContent.Create(decision);
                }
                return response;
            }
            var path = request.RequestUri!.AbsolutePath;
            fixture.arrivals.AddOrUpdate(path, 1, (_, previous) => previous + 1);
            if (request.Headers.Authorization != null) fixture.proofs[path] = request.Headers.Authorization;
            return await base.SendAsync(request, ct);
        }
    }

    public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
        new HttpMessageInvoker(new Capture(this, context.ClusterId == "authorization"));

    public int Count(string path) => arrivals.GetValueOrDefault(path);

    public Task<int> DirectAsync(string path) => GetAsync(path, proofs[path]);

    public async Task<int> DirectPostAsync(string path, object body)
    {
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(service) };
        client.DefaultRequestHeaders.Authorization = proofs[path];
        using var response = await client.PostAsJsonAsync(path, body);
        return (int)response.StatusCode;
    }

    public Task<int> DirectLatestAsync(string path) =>
        GetAsync(path, new AuthenticationHeaderValue("Bearer", latest ?? throw new InvalidOperationException()));

    private async Task<int> GetAsync(string path, AuthenticationHeaderValue proof)
    {
        using var client = new HttpClient(BrowserFixture.LocalHandler()) { BaseAddress = new Uri(service) };
        client.DefaultRequestHeaders.Authorization = proof;
        using var response = await client.GetAsync(path);
        return (int)response.StatusCode;
    }

    public async Task DisableAsync(string operation)
    {
        var catalog = $"applications/{application}/modules/{module}/manifest";
        var revision = (await AdminAsync(catalog)).GetProperty("revision").GetString();
        await AdminAsync(catalog + "/overrides", "PUT", new { revision, codes = new[] { operation }, disabled = true });
    }

    public async Task AssertDenialsAsync()
    {
        var audit = (await AdminAsync("audit")).EnumerateArray().Where(row =>
            row.GetProperty("application").GetString() == application);
        Assert.Contains(audit, row => row.GetProperty("action").GetString() == "ApiAllowed" &&
            row.GetProperty("result").GetString() == "成功");
        var denials = audit.Where(row => row.GetProperty("action").GetString() == "ApiDenied").ToArray();
        Assert.True(denials.Length >= 2);
        Assert.All(denials, row => Assert.Equal("拒绝", row.GetProperty("result").GetString()));
    }

    public async ValueTask DisposeAsync()
    {
        await using var browser = site;
        if (fileEnvironment != null) await fileEnvironment.DisposeAsync();
        storage?.Delete(true);
        modelDirectory?.Delete(true);
        await using var app = gateway;
        using var process = node;
        if (process is { HasExited: false })
        {
            process.Kill();
            await process.WaitForExitAsync();
        }
    }
}
