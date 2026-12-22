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
    private readonly PostgreSqlContainer database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
    private readonly RedisContainer redis = new RedisBuilder().WithImage("redis:7-alpine").Build();
    private readonly List<WebApplication> hosts = [];
    private IPlaywright? playwright;
    private IBrowser? browser;
    public IConfiguration Settings { get; } = new ConfigurationBuilder().AddInMemoryCollection().Build();
    public string Password { get; } = "Ab!" + Guid.NewGuid();
    public string Home => Settings["IAM:Home"]!;

    private static int Port()
    {
        using var socket = new TcpListener(IPAddress.Loopback, 0);
        socket.Start();
        return ((IPEndPoint)socket.LocalEndpoint).Port;
    }

    public sealed class SessionClock : TimeProvider
    {
        private readonly DateTimeOffset start = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        public int Minutes { get; set; }
        public override DateTimeOffset GetUtcNow() => start.AddMinutes(Minutes);
    }

    public HttpClient? Replica { get; private set; }

    public async Task StartAsync(SessionClock? clock = null)
    {
        await Task.WhenAll(database.StartAsync(), redis.StartAsync());
        Settings["ConnectionStrings:Default"] = database.GetConnectionString();
        Settings["ConnectionStrings:Redis"] = redis.GetConnectionString();
        Settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        Settings["Issuer"] = $"https://localhost:{Port()}/";
        Settings["IAM:Home"] = $"https://127.0.0.1:{Port()}/";
        Settings["File:Home"] = "https://file.example.org/";
        foreach (var code in new[] { "IAM", "File" }) Settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        await Bootstrap.RunAsync(Settings);
        await LoginFixture.CreateReaderAsync(Settings, Password);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(root.FullName, "apps"))) root = root.Parent!;
        string[] Args(string origin, string application) => ["--environment=Testing", "--urls=" + origin,
            "--webroot=" + Path.Combine(root.FullName, "apps", application, "dist")];
        hosts.Add(await AuthServer.CreateAsync(Args(Settings["Issuer"]!, "sso"), Settings,
            web => { if (clock != null) web.ConfigureServices(s => s.AddSingleton<TimeProvider>(clock)); }));
        var keys = new EphemeralDataProtectionProvider();
        WebApplication Gateway(bool replica) => WebGateway.Create(Args(Home, "iam-admin"), Settings, web =>
        {
            if (replica) web.UseTestServer();
            web.ConfigureServices(s =>
            {
                s.AddSingleton(keys);
                if (clock != null) s.AddSingleton<TimeProvider>(clock);
                s.ConfigureAll<OpenIdConnectOptions>(o => o.BackchannelHttpHandler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback = (r, cert, _, _) =>
                        r.RequestUri?.IsLoopback == true && cert?.Subject == "CN=localhost"
                });
            });
        });
        hosts.Add(Gateway(false));
        if (clock != null) hosts.Add(Gateway(true));
        foreach (var host in hosts) await host.StartAsync();
        if (clock != null)
        {
            Replica = hosts.Last().GetTestClient();
            Replica.BaseAddress = new Uri(Home);
        }
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new() { Channel = "chrome" });
    }

    public Task<IBrowserContext> NewContextAsync() =>
        browser!.NewContextAsync(new() { IgnoreHTTPSErrors = true, Permissions = ["clipboard-read", "clipboard-write"] });

    public async ValueTask DisposeAsync()
    {
        Replica?.Dispose();
        if (browser != null) await browser.DisposeAsync();
        playwright?.Dispose();
        foreach (var host in hosts) await host.DisposeAsync();
        await redis.DisposeAsync();
        await database.DisposeAsync();
    }
}
