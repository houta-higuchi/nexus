using System.Collections.Concurrent;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.HttpApi.Host;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Configuration;

public class NacosStartupTests
{
    public NacosStartupTests()
    {
    }

    private const string Retention = "Audit:RetentionDays";
    private const string Document = """{"Audit":{"RetentionDays":7},"Remote":{"Active":true}}""";

    [Fact]
    public async Task LoopbackLoginAndReadBypassTheDefaultProxyAsync()
    {
        var requests = 0;
        Task ProxyAsync(HttpContext context)
        {
            Interlocked.Increment(ref requests);
            return FailAsync(context, 403);
        }

        await using var proxy = await ListenAsync(ProxyAsync, ProxyAsync);
        await using var endpoint = await ListenAsync(context => WriteConfigAsync(context, Document));
        var original = HttpClient.DefaultProxy;
        try
        {
            HttpClient.DefaultProxy = new WebProxy(proxy.Urls.Single());
            await using var host = await IamHost.CreateAsync(["--environment=Testing"], Bootstrap(endpoint),
                web => web.UseTestServer());
            Assert.Equal("7", host.Configuration[Retention]);
            Assert.Equal(0, requests);
        }
        finally
        {
            HttpClient.DefaultProxy = original;
        }
    }

    [Fact]
    public async Task CleanupReportsInvalidRetentionWithoutLoggingItsValueAsync()
    {
        const string invalid = """{"Audit":{"RetentionDays":"retention-canary"}}""";
        await using var endpoint = await ListenAsync(context => WriteConfigAsync(context, invalid));
        var logs = new CleanupLogs();
        await using var host = await IamHost.CreateAsync(["--environment=Testing"], Bootstrap(endpoint),
            web => web.UseTestServer().ConfigureLogging(logging => logging.ClearProviders().AddProvider(logs)));

        await host.StartAsync();
        await logs.Failed.Task.WaitAsync(TimeSpan.FromMinutes(1));
        await host.StopAsync();

        var output = string.Join(Environment.NewLine, logs.Messages);
        Assert.Contains("AuditCleanupJob", output);
        Assert.Contains("InvalidOperationException", output);
        Assert.DoesNotContain("retention-canary", output);
    }

    private sealed class CleanupLogs : ILoggerProvider, ILogger
    {
        internal readonly ConcurrentQueue<string> Messages = new ConcurrentQueue<string>();
        internal readonly TaskCompletionSource Failed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public CleanupLogs()
        {
        }

        public ILogger CreateLogger(string categoryName) => this;
        public bool IsEnabled(LogLevel logLevel) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public void Dispose() { }

        public void Log<TState>(LogLevel level, EventId eventId, TState state, Exception? error,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, error);
            Messages.Enqueue(message + Environment.NewLine + error);
            if (level == LogLevel.Error && message.Contains("Periodic job AuditCleanupJob failed"))
                Failed.TrySetResult();
        }
    }

    [Fact]
    public async Task RestartResolvesEachKeyFromTheHighestRemainingSourceAsync()
    {
        var document = Document;
        await using var endpoint = await ListenAsync(context => WriteConfigAsync(context, document));
        var settings = Bootstrap(endpoint);
        var root = Directory.CreateTempSubdirectory();
        var original = Environment.GetEnvironmentVariable("Audit__RetentionDays");
        try
        {
            await System.IO.File.WriteAllTextAsync(Path.Combine(root.FullName, "appsettings.json"),
                """{"Audit":{"RetentionDays":30}}""");
            string[] args = ["--environment=Testing", "--contentRoot=" + root.FullName];

            async Task VerifyAsync(string days, params string[] extra)
            {
                await using var host = await IamHost.CreateAsync([.. args, .. extra], settings, web => web.UseTestServer());
                Assert.Equal(days, host.Configuration[Retention]);
                Assert.True(host.Configuration.GetValue<bool>("Remote:Active"));
            }

            Environment.SetEnvironmentVariable("Audit__RetentionDays", "14");
            settings[Retention] = "28";
            await VerifyAsync("28", "--Audit:RetentionDays=21");
            settings = Bootstrap(endpoint);
            await VerifyAsync("21", "--Audit:RetentionDays=21");
            await VerifyAsync("14");
            Environment.SetEnvironmentVariable("Audit__RetentionDays", null);
            await VerifyAsync("7");
            document = """{"Remote":{"Active":true}}""";
            await VerifyAsync("30");
        }
        finally
        {
            Environment.SetEnvironmentVariable("Audit__RetentionDays", original);
            root.Delete(true);
        }
    }

    [Theory]
    [InlineData("login", "unauthorized")]
    [InlineData("login", "redirect")]
    [InlineData("login", "no-token")]
    [InlineData("read", "denied")]
    [InlineData("read", "server-error")]
    [InlineData("read", "business-error")]
    [InlineData("read", "invalid-data")]
    [InlineData("read", "invalid-result-code")]
    [InlineData("read", "nonzero-error-code")]
    [InlineData("read", "empty-response")]
    [InlineData("document", """{"Site":"File"}""")]
    [InlineData("document", """{"File":{"Home":"secret-canary"}}""")]
    [InlineData("document", """{"IAM":{"secret":"secret-canary"}}""")]
    [InlineData("document", """{"Nexus":{"DataProtection":{"Keys":"secret-canary"}}}""")]
    [InlineData("document", """{"Nexus":{"HttpClients":{"Issuer":{"ClientCertificate":"secret-canary"}}}}""")]
    [InlineData("document", """{"ConnectionStrings":{"Default":"secret-canary"}}""")]
    [InlineData("document", """{"ASPNETCORE_URLS":"secret-canary"}""")]
    [InlineData("document", "")]
    [InlineData("document", "  ")]
    [InlineData("document", "[]")]
    [InlineData("document", """{"value":"secret-canary",}""")]
    [InlineData("document", """{"A":1,"a":2}""")]
    [InlineData("document", """{"A":{"X":1},"a":{"Y":2}}""")]
    [InlineData("document", """{"A:B":1,"a":{"b":2}}""")]
    [InlineData("document", """{"NACOS":{"Enabled":false}}""")]
    [InlineData("document", """{"nacos:password":"secret-canary"}""")]
    public async Task RemoteFailurePreventsStartupWithoutDisclosingSecretsAsync(string stage, string fault)
    {
        var attempts = 0;
        await using var endpoint = await ListenAsync(context => fault switch
        {
            "denied" => FailAsync(context, 403),
            "server-error" => FailAsync(context, 500),
            "business-error" => context.Response.WriteAsJsonAsync(new { code = 403, data = new { content = Document } }),
            "invalid-data" => WriteConfigAsync(context, Document, success: false),
            "invalid-result-code" => WriteConfigAsync(context, Document, resultCode: 404),
            "nonzero-error-code" => WriteConfigAsync(context, Document, errorCode: 1),
            "empty-response" => Task.CompletedTask,
            _ => WriteConfigAsync(context, fault)
        }, context =>
        {
            Interlocked.Increment(ref attempts);
            if (fault == "redirect")
            {
                context.Response.Redirect("/nacos/v3/auth/user/login", preserveMethod: true, permanent: false);
                return Task.CompletedTask;
            }
            if (fault == "no-token") return context.Response.WriteAsJsonAsync(new { message = "body-canary" });
            if (fault == "unauthorized") return FailAsync(context, 401);
            return LoginAsync(context);
        });
        await AssertStartupFailureAsync(Bootstrap(endpoint), stage);
        Assert.Equal(1, attempts);
    }

    private static Task FailAsync(HttpContext context, int status)
    {
        context.Response.StatusCode = status;
        return context.Response.WriteAsync("body-canary");
    }

    private static async Task AssertStartupFailureAsync(IConfiguration settings, string stage)
    {
        var output = Console.Out;
        var error = Console.Error;
        using var logs = new StringWriter();
        try
        {
            Console.SetOut(logs);
            Console.SetError(logs);
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            {
                await using var host = await IamHost.CreateAsync(
                    ["--environment=Testing", "--Audit:RetentionDays=30"], settings, web => web.UseTestServer());
            });
            Assert.Contains("Nacos " + stage, exception.Message);
            Assert.DoesNotContain("canary", exception + logs.ToString());
            Assert.DoesNotContain("http://", exception + logs.ToString());
        }
        finally
        {
            Console.SetOut(output);
            Console.SetError(error);
        }
    }

    private static Task LoginAsync(HttpContext context)
    {
        return context.Response.WriteAsJsonAsync(new { accessToken = "token-canary" });
    }

    [Theory]
    [InlineData("Enabled", "bad-canary")]
    [InlineData("ServerUrl", null)]
    [InlineData("ServerUrl", "https://secret-canary@127.0.0.1:1/nacos")]
    [InlineData("ServerUrl", "https://127.0.0.1:1/nacos?token=secret-canary")]
    [InlineData("ServerUrl", "http://insecure.invalid/nacos")]
    [InlineData("NamespaceId", null)]
    [InlineData("Group", null)]
    [InlineData("DataId", null)]
    [InlineData("Username", null)]
    [InlineData("Password", null)]
    [InlineData("TimeoutSeconds", "0")]
    public async Task InvalidBootstrapFailsBeforeLoginAsync(string key, string? value)
    {
        var requests = 0;
        Task CountAsync(HttpContext context)
        {
            Interlocked.Increment(ref requests);
            return FailAsync(context, 401);
        }
        await using var endpoint = await ListenAsync(CountAsync, CountAsync);
        var settings = Bootstrap(endpoint);
        settings["Nacos:" + key] = value;
        await AssertStartupFailureAsync(settings, "bootstrap");
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task LoginAndReadShareOneDeadlineAsync()
    {
        await using var endpoint = await ListenAsync(async context =>
        {
            await Task.Delay(1400, context.RequestAborted);
            await WriteConfigAsync(context, Document);
        }, async context =>
        {
            await Task.Delay(1400, context.RequestAborted);
            await LoginAsync(context);
        });

        var settings = Bootstrap(endpoint);
        settings["Nacos:TimeoutSeconds"] = "2";
        var error = await Assert.ThrowsAsync<TimeoutException>(() =>
            IamHost.CreateAsync(["--environment=Testing", "--Audit:RetentionDays=30"], settings));
        Assert.Contains("Nacos", error.Message);
        Assert.DoesNotContain("canary", error.ToString());
    }

    [Fact]
    public async Task CallerCanCancelDuringTheReadAsync()
    {
        using var cancellation = new CancellationTokenSource();
        await using var endpoint = await ListenAsync(async context =>
        {
            cancellation.Cancel();
            await Task.Delay(2000, context.RequestAborted);
            await WriteConfigAsync(context, Document);
        });
        var exception = await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            IamHost.CreateAsync(["--environment=Testing", "--Audit:RetentionDays=30"], Bootstrap(endpoint),
                cancellationToken: cancellation.Token));
        Assert.Equal(cancellation.Token, exception.CancellationToken);
        Assert.DoesNotContain("canary", exception.ToString());
    }

    [Fact]
    public async Task DisabledAndUnspecifiedSwitchesMakeNoRequestsAndKeepNinetyDaysAsync()
    {
        var requests = 0;
        Task CountAsync(HttpContext context)
        {
            Interlocked.Increment(ref requests);
            return FailAsync(context, 403);
        }

        await using var endpoint = await ListenAsync(CountAsync, CountAsync);
        await using var fixture = new AdminFixture();
        var settings = fixture.Settings;
        settings["Nacos:ServerUrl"] = endpoint.Urls.Single() + "/nacos";
        await fixture.StartAsync();

        foreach (var enabled in new[] { null, "false" })
        {
            if (enabled != null) settings["Nacos:Enabled"] = enabled;
            await using var host = await IamHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
            await host.StartAsync();
            Assert.Null(host.Configuration[Retention]);
            await AuditFixture.VerifyRetentionAsync(host, 90);
            await host.StopAsync();
        }
        Assert.Equal(0, requests);
    }

    [Fact]
    public async Task TheLoadedDocumentSurvivesDisconnectionUntilTheHostRestartsAsync()
    {
        var document = Document;
        var reads = 0;
        Task ReadAsync(HttpContext context)
        {
            Interlocked.Increment(ref reads);
            return WriteConfigAsync(context, document);
        }

        await using var endpoint = await ListenAsync(ReadAsync);
        var settings = Bootstrap(endpoint);
        await using var host = await IamHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        Assert.Equal("7", host.Configuration[Retention]);
        document = """{"Audit":{"RetentionDays":14}}""";
        await endpoint.StopAsync();
        Assert.Equal("7", host.Configuration[Retention]);
        Assert.Equal(1, reads);

        await using var recovered = await ListenAsync(ReadAsync);
        await using var next = await IamHost.CreateAsync(["--environment=Testing"], Bootstrap(recovered), web => web.UseTestServer());
        Assert.Equal("14", next.Configuration[Retention]);
        Assert.Equal("7", host.Configuration[Retention]);
        Assert.Equal(2, reads);
    }

    [Fact]
    public async Task AuthenticationAndGatewayStartupHonorCancellationAsync()
    {
        var token = new CancellationToken(canceled: true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Nexus.AuthServer.AuthServer.CreateAsync(["--environment=Testing"], cancellationToken: token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], cancellationToken: token));
    }

    [Theory]
    [InlineData("auth-server")]
    [InlineData("iam-gateway")]
    [InlineData("file-gateway")]
    [InlineData("iam-api")]
    [InlineData("file-api")]
    [InlineData("file-worker")]
    public async Task EachProcessReadsItsOwnSnapshotBeforeOperatingAsync(string name)
    {
        var requests = 0;
        await using var endpoint = await ListenAsync(context =>
        {
            Interlocked.Increment(ref requests);
            return context.Request.Query["dataId"] == name + ".json"
                ? WriteConfigAsync(context, Document)
                : FailAsync(context, 403);
        });
        var config = Bootstrap(endpoint);
        config["Nacos:DataId"] = name + ".json";
        config["Issuer"] = "https://auth.example.org/";
        config["ConnectionStrings:File"] = "Host=127.0.0.1;Database=fixture";
        config["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";
        var site = name == "file-gateway" ? "File" : "IAM";
        config["Site"] = site;
        config[site + ":Home"] = $"https://{site}.example.org/";
        config[site + ":Secret"] = Guid.NewGuid().ToString("N");
        string[] args = ["--environment=Testing"];
        if (name == "file-worker")
        {
            using var worker = await Nexus.File.Worker.FileWorker.CreateAsync(args, config);
            Assert.Equal("7", worker.Services.GetRequiredService<IConfiguration>()[Retention]);
        }
        else
        {
            await using var app = name switch
            {
                "auth-server" => await Nexus.AuthServer.AuthServer.CreateAsync(args, config),
                "file-api" => await Nexus.File.HttpApi.Host.FileHost.CreateAsync(args, config),
                "iam-api" => await IamHost.CreateAsync(args, config),
                _ => await Nexus.WebGateway.WebGateway.CreateAsync(args, config)
            };
            Assert.Equal("7", app.Configuration[Retention]);
        }
        Assert.Equal(1, requests);
    }

    private static IConfiguration Bootstrap(WebApplication endpoint)
    {
        return new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Nacos:Enabled"] = "true",
            ["Nacos:ServerUrl"] = endpoint.Urls.Single() + "/nacos",
            ["Nacos:NamespaceId"] = "testing",
            ["Nacos:Group"] = "NEXUS",
            ["Nacos:DataId"] = "iam-api.json",
            ["Nacos:Username"] = "reader-canary",
            ["Nacos:Password"] = "password-canary"
        }).Build();
    }

    private static async Task<WebApplication> ListenAsync(RequestDelegate read, RequestDelegate? login = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.MapPost("/nacos/v3/auth/user/login", login ?? LoginAsync);
        app.MapGet("/nacos/v3/client/cs/config", read);
        await app.StartAsync();
        return app;
    }

    private static Task WriteConfigAsync(HttpContext context, string document,
        bool success = true, int resultCode = 200, int errorCode = 0)
    {
        if (context.Request.Headers.Authorization != "Bearer token-canary" ||
            context.Request.QueryString.Value?.Contains("canary") == true)
            return FailAsync(context, 403);
        return context.Response.WriteAsJsonAsync(new { code = 0, data = new { content = document, success, resultCode, errorCode } });
    }
}
