using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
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
    public async Task Restart_resolves_each_key_from_the_highest_remaining_source()
    {
        var document = Document;
        await using var endpoint = await ListenAsync(context => WriteConfigAsync(context, document));
        var settings = Bootstrap(endpoint);
        var root = Directory.CreateTempSubdirectory();
        var original = Environment.GetEnvironmentVariable("Audit__RetentionDays");
        try
        {
            await File.WriteAllTextAsync(Path.Combine(root.FullName, "appsettings.json"),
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
    [InlineData("document", "")]
    [InlineData("document", "  ")]
    [InlineData("document", "[]")]
    [InlineData("document", """{"value":"secret-canary",}""")]
    [InlineData("document", """{"A":1,"a":2}""")]
    [InlineData("document", """{"A":{"X":1},"a":{"Y":2}}""")]
    [InlineData("document", """{"A:B":1,"a":{"b":2}}""")]
    [InlineData("document", """{"NACOS":{"Enabled":false}}""")]
    [InlineData("document", """{"nacos:password":"secret-canary"}""")]
    public async Task Remote_failure_prevents_startup_without_disclosing_secrets(string stage, string fault)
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
    public async Task Invalid_bootstrap_fails_before_login(string key, string? value)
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
    public async Task Login_and_read_share_one_deadline()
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
    public async Task Caller_can_cancel_during_the_read()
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
    public async Task Disabled_and_unspecified_switches_make_no_requests_and_keep_ninety_days()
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
    public async Task The_loaded_document_survives_disconnection_until_the_host_restarts()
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
