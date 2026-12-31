using System.Net.Sockets;
using System.Net;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Integration.TestBase.Fixtures;
using AuthHost = Nexus.AuthServer.AuthServer;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Fixtures;

public sealed class BrowserFixture : IAsyncDisposable
{
    public BrowserFixture()
    {
    }

    private readonly TestEnvironment _environment = new TestEnvironment();
    private IStartupFilter? _iamFilter;
    internal IStartupFilter? IamFilter { get { return _iamFilter; } set { _iamFilter = value; } }
    private Testcontainers.Redis.RedisContainer _redis = null!;
    private IPlaywright? playwright;
    private IBrowser? browser;

    public IConfiguration Settings
    {
        get { return _environment.Settings; }
    }

    private readonly string _password = "Ab!" + Guid.NewGuid();

    public string Password
    {
        get { return _password; }
    }

    public string Home
    {
        get { return Settings["IAM:Home"]!; }
    }

    public string FileHome
    {
        get { return Settings["File:Home"]!; }
    }

    private readonly string _deskHome = $"https://desk.test:{Port()}/";

    public string DeskHome
    {
        get { return _deskHome; }
    }

    private TestEnvironment? _desk;

    public async Task StartDeskAsync(string secret)
    {
        if (_desk != null) await _desk.DisposeAsync();
        _desk = new TestEnvironment();
        var config = new ConfigurationBuilder().AddConfiguration(Settings).AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Site"] = "Desk", ["Desk:Home"] = DeskHome,
                ["Desk:ClientId"] = "desk-one", ["Desk:Secret"] = secret
            }).Build();
        var desk = await GatewayHost.CreateAsync(["--environment=Testing", "--urls=" + DeskHome.Replace("desk.test", "127.0.0.1"),
            "--webroot=" + Path.Combine(AppContext.BaseDirectory, "TestData", "Desk")], config,
            web => web.ConfigureServices(s =>
                s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = LocalHandler())));
        await _desk.StartHostAsync(desk);
    }

    internal static int Port()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }

    public sealed class DelayedLogout : HttpMessageHandler
    {
        public DelayedLogout()
        {
        }

        private Func<Task>? _onReceive;
        public bool HasTraceContext;

        public Func<Task>? OnReceive
        {
            get { return _onReceive; }
            set { _onReceive = value; }
        }

        private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _messages =
            new System.Collections.Concurrent.ConcurrentDictionary<string, string>();

        public System.Collections.Concurrent.ConcurrentDictionary<string, string> Messages
        {
            get { return _messages; }
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            HasTraceContext |= request.Headers.Contains("traceparent") || request.Headers.Contains("tracestate") ||
                request.Headers.Contains("baggage") || request.Headers.Contains("Correlation-Context");
            if (OnReceive != null) await OnReceive();
            Messages[request.RequestUri!.AbsoluteUri] = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }

    public Task StopRedisAsync() => _redis.StopAsync();

    private HttpClient? _replica;

    public HttpClient? Replica
    {
        get { return _replica; }
        private set { _replica = value; }
    }

    public async Task StartAsync(TimeProvider? clock = null, bool includeFile = false, DelayedLogout? logout = null, bool includeApi = false,
        bool seedReader = true, Func<string, Task<string>>? startFileApi = null)
    {
        await _environment.StartPostgreSqlAsync();
        _redis = await _environment.StartRedisAsync();
        Settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        Settings["Issuer"] = $"https://localhost:{Port()}/";
        Settings["IAM:Home"] = $"https://127.0.0.1:{Port()}/";
        Settings["File:Home"] = $"https://file.test:{Port()}/";
        if (includeFile) Settings["IAM:Api"] = "https://localhost:1/";
        foreach (var code in new[] { "IAM", "File" }) Settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        await DbBootstrap.RunAsync(Settings);
        if (seedReader) await LoginFixture.CreateReaderAsync(Settings, Password);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "apps"))) root = root.Parent!;
        string[] Args(string origin, string application) => ["--environment=Testing", "--urls=" + origin,
            "--webroot=" + Path.Combine(root.FullName, "apps", application, "dist")];
        await _environment.StartHostAsync(await AuthHost.CreateAsync(Args(Settings["Issuer"]!, "sso"), Settings,
            web => web.ConfigureServices(s =>
            {
                if (clock != null) s.AddSingleton<TimeProvider>(clock);
                if (logout != null)
                    s.PostConfigure<Microsoft.Extensions.Http.HttpClientFactoryOptions>("logout", o =>
                        o.HttpMessageHandlerBuilderActions.Add(b => b.PrimaryHandler = logout));
            })));
        if (includeApi)
        {
            Settings["IAM:Api"] = $"https://localhost:{Port()}/";
            if (includeFile && Settings["File:GatewayCredential"] != null)
                Settings["File:Authorization:Authority"] = Settings["IAM:Api"];
            Settings["IAM:GatewayCredential"] = GatewayLogin.ConfigureCredential(Settings);
            await _environment.StartHostAsync(await Nexus.Iam.HttpApi.Host.IamHost.CreateAsync(
                ["--environment=Testing", "--urls=" + Settings["IAM:Api"]], Settings,
                web => web.ConfigureServices(s =>
                {
                    s.AddHttpClient("Issuer").ConfigurePrimaryHttpMessageHandler(LocalHandler);
                    if (includeFile)
                    {
                        s.AddHttpClient("AssistantTask").ConfigurePrimaryHttpMessageHandler(LocalHandler);
                        s.AddHttpClient("AttachmentTask").ConfigurePrimaryHttpMessageHandler(LocalHandler);
                    }
                    if (IamFilter != null) s.AddSingleton(IamFilter);
                })));
        }
        if (includeFile && startFileApi != null)
            Settings["File:Api"] = await startFileApi(Settings["Issuer"]!);

        var keys = new EphemeralDataProtectionProvider();
        async Task<WebApplication> Gateway(string site, bool replica = false)
        {
            var config = new ConfigurationBuilder().AddConfiguration(Settings).AddInMemoryCollection(
                new Dictionary<string, string?> { ["Site"] = site }).Build();
            var origin = site == "File" ? FileHome.Replace("file.test", "127.0.0.1") : Home;
            return await GatewayHost.CreateAsync(Args(origin, site.ToLowerInvariant() + "-admin"), config, web =>
            {
                if (replica) web.UseTestServer();
                web.ConfigureServices(s =>
                {
                    if (site == "IAM") s.AddSingleton(keys);
                    if (includeApi || config["File:Api"] != null) s.AddSingleton<Yarp.ReverseProxy.Forwarder.IForwarderHttpClientFactory, LocalForwarder>();
                    if (clock != null) s.AddSingleton<TimeProvider>(clock);
                    s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback = (r, cert, _, _) =>
                            r.RequestUri?.IsLoopback == true && cert?.Subject == "CN=localhost"
                    });
                });
            });
        }
        await _environment.StartHostAsync(await Gateway("IAM"));
        if (includeFile) await _environment.StartHostAsync(await Gateway("File"));
        if (clock != null)
        {
            var replica = await Gateway("IAM", true);
            await _environment.StartHostAsync(replica);
            Replica = replica.GetTestClient();
            Replica.BaseAddress = new Uri(Home);
        }
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = "chrome",
            Args = ["--host-resolver-rules=MAP localhost 127.0.0.1, MAP file.test 127.0.0.1, MAP desk.test 127.0.0.1, MAP assistant.test 127.0.0.1, MAP aiadmin.test 127.0.0.1", "--no-proxy-server"]
        });
    }

    internal static HttpClientHandler LocalHandler() => new()
    {
        UseCookies = false, AllowAutoRedirect = false,
        ServerCertificateCustomValidationCallback = (r, cert, _, _) =>
            r.RequestUri?.IsLoopback == true && cert?.Subject == "CN=localhost"
    };

    private sealed class LocalForwarder : Yarp.ReverseProxy.Forwarder.IForwarderHttpClientFactory
    {
        public LocalForwarder()
        {
        }

        public HttpMessageInvoker CreateClient(Yarp.ReverseProxy.Forwarder.ForwarderHttpClientContext context)
            => new(LocalHandler());
    }

    public async Task<IBrowserContext> NewContextAsync()
    {
        var context = await browser!.NewContextAsync(new()
        {
            IgnoreHTTPSErrors = true,
            Permissions = ["clipboard-read", "clipboard-write"]
        });
        context.RequestFailed += (_, request) =>
        {
            if (request.Failure is { } failure && failure.StartsWith("net::ERR_", StringComparison.Ordinal))
                Report(request, failure[5..]);
        };
        context.Response += (_, response) =>
        {
            if (response.Status >= 400 && response.Request.ResourceType is "document" or "script")
                Report(response.Request, response.Status.ToString(System.Globalization.CultureInfo.InvariantCulture));
        };
        return context;
    }

    private static void Report(IRequest request, string code)
    {
        if (request.ResourceType is not ("document" or "script" or "fetch")) return;
        if (!Uri.TryCreate(request.Url, UriKind.Absolute, out var url)) return;
        var site = url.Host switch
        {
            "localhost" => "issuer",
            "127.0.0.1" => "iam",
            "file.test" => "file",
            "desk.test" => "desk",
            _ => null
        };
        if (site != null && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_'))
            Console.WriteLine($"browser-check={site}/{request.ResourceType}/{code}");
    }

    public async ValueTask DisposeAsync()
    {
        await using var environment = _environment;
        using var replica = Replica;
        using var driver = playwright;
        await using var instance = browser;
        if (_desk != null) await _desk.DisposeAsync();
    }
}
