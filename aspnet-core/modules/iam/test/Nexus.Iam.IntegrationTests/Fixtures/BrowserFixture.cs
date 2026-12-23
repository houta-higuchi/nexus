using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.TestHost;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

public sealed class BrowserFactAttribute : FactAttribute
{
    public BrowserFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("NEXUS_BROWSER") != "1")
            Skip = "需构建前端并设置 NEXUS_BROWSER=1";
    }
}

public sealed class BrowserFixture : IAsyncDisposable
{
    public BrowserFixture()
    {
    }

    private readonly PostgreSqlContainer database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private readonly RedisContainer redis = new RedisBuilder().WithImage("redis:7-alpine").Build();
    private readonly List<WebApplication> hosts = new List<WebApplication>();
    private IPlaywright? playwright;
    private IBrowser? browser;
    private readonly IConfiguration _settings = new ConfigurationBuilder().AddInMemoryCollection().Build();

    public IConfiguration Settings
    {
        get { return _settings; }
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

    private WebApplication? desk;

    public async Task StartDeskAsync(string secret)
    {
        if (desk != null)
        {
            await desk.StopAsync();
            await desk.DisposeAsync();
            hosts.Remove(desk);
        }
        var config = new ConfigurationBuilder().AddConfiguration(Settings).AddInMemoryCollection(
            new Dictionary<string, string?>
            {
                ["Site"] = "Desk", ["Desk:Home"] = DeskHome,
                ["Desk:ClientId"] = "desk-one", ["Desk:Secret"] = secret
            }).Build();
        desk = await WebGateway.CreateAsync(["--environment=Testing", "--urls=" + DeskHome.Replace("desk.test", "127.0.0.1"),
            "--webroot=" + Path.Combine(AppContext.BaseDirectory, "Desk")], config,
            web => web.ConfigureServices(s =>
                s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = LocalHandler())));
        hosts.Add(desk);
        await desk.StartAsync();
    }

    private static int Port()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }

    public sealed class SessionClock : TimeProvider
    {
        public SessionClock()
        {
        }

        private readonly DateTimeOffset start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        private int _minutes;

        public int Minutes
        {
            get { return _minutes; }
            set { _minutes = value; }
        }

        public override DateTimeOffset GetUtcNow() => start.AddMinutes(Minutes);
    }

    public sealed class DelayedLogout : HttpMessageHandler
    {
        public DelayedLogout()
        {
        }

        private Func<Task>? _onReceive;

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
            if (OnReceive != null) await OnReceive();
            Messages[request.RequestUri!.AbsoluteUri] = await request.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
        }
    }

    public Task StopRedisAsync() => redis.StopAsync();

    private HttpClient? _replica;

    public HttpClient? Replica
    {
        get { return _replica; }
        private set { _replica = value; }
    }

    public async Task StartAsync(SessionClock? clock = null, bool includeFile = false, DelayedLogout? logout = null, bool includeApi = false, bool seedReader = true)
    {
        await Task.WhenAll(database.StartAsync(), redis.StartAsync());
        Settings["ConnectionStrings:Default"] = database.GetConnectionString();
        Settings["ConnectionStrings:Redis"] = redis.GetConnectionString();
        Settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        Settings["Issuer"] = $"https://localhost:{Port()}/";
        Settings["IAM:Home"] = $"https://127.0.0.1:{Port()}/";
        Settings["File:Home"] = $"https://file.test:{Port()}/";
        if (includeFile) Settings["IAM:Api"] = "https://localhost:1/";
        foreach (var code in new[] { "IAM", "File" }) Settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        await Bootstrap.RunAsync(Settings);
        if (seedReader) await LoginFixture.CreateReaderAsync(Settings, Password);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "apps"))) root = root.Parent!;
        string[] Args(string origin, string application) => ["--environment=Testing", "--urls=" + origin,
            "--webroot=" + Path.Combine(root.FullName, "apps", application, "dist")];
        hosts.Add(await AuthServer.CreateAsync(Args(Settings["Issuer"]!, "sso"), Settings,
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
            hosts.Add(await Nexus.Iam.HttpApi.Host.IamHost.CreateAsync(
                ["--environment=Testing", "--urls=" + Settings["IAM:Api"]], Settings,
                web => web.ConfigureServices(s => s.AddHttpClient("Issuer")
                    .ConfigurePrimaryHttpMessageHandler(LocalHandler))));
        }
        var keys = new EphemeralDataProtectionProvider();
        async Task<WebApplication> Gateway(string site, bool replica = false)
        {
            var config = new ConfigurationBuilder().AddConfiguration(Settings).AddInMemoryCollection(
                new Dictionary<string, string?> { ["Site"] = site }).Build();
            var origin = site == "File" ? FileHome.Replace("file.test", "127.0.0.1") : Home;
            return await WebGateway.CreateAsync(Args(origin, site.ToLowerInvariant() + "-admin"), config, web =>
            {
                if (replica) web.UseTestServer();
                web.ConfigureServices(s =>
                {
                    if (site == "IAM") s.AddSingleton(keys);
                    if (includeApi) s.AddSingleton<Yarp.ReverseProxy.Forwarder.IForwarderHttpClientFactory, LocalForwarder>();
                    if (clock != null) s.AddSingleton<TimeProvider>(clock);
                    s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = new HttpClientHandler
                    {
                        ServerCertificateCustomValidationCallback = (r, cert, _, _) =>
                            r.RequestUri?.IsLoopback == true && cert?.Subject == "CN=localhost"
                    });
                });
            });
        }
        hosts.Add(await Gateway("IAM"));
        if (includeFile) hosts.Add(await Gateway("File"));
        if (clock != null) hosts.Add(await Gateway("IAM", true));
        foreach (var host in hosts) await host.StartAsync();
        if (clock != null)
        {
            Replica = hosts.Last().GetTestClient();
            Replica.BaseAddress = new Uri(Home);
        }
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new()
        {
            Channel = "chrome",
            Args = ["--host-resolver-rules=MAP file.test 127.0.0.1, MAP desk.test 127.0.0.1", "--no-proxy-server"]
        });
    }

    private static HttpClientHandler LocalHandler() => new()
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

    public Task<IBrowserContext> NewContextAsync() =>
        browser!.NewContextAsync(new() { IgnoreHTTPSErrors = true, Permissions = ["clipboard-read", "clipboard-write"] });

    public async ValueTask DisposeAsync()
    {
        Replica?.Dispose();
        if (browser != null) await browser.DisposeAsync();
        playwright?.Dispose();
        foreach (var host in hosts.AsEnumerable().Reverse())
        {
            await host.StopAsync();
            await host.DisposeAsync();
        }
        await redis.DisposeAsync();
        await database.DisposeAsync();
    }
}
