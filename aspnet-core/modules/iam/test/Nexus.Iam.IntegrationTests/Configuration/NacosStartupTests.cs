using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Nexus.Iam.HttpApi.Host;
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

    private static async Task<WebApplication> ListenAsync(RequestDelegate read)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        var app = builder.Build();
        app.MapPost("/nacos/v3/auth/user/login", () => Results.Json(new { accessToken = "token-canary" }));
        app.MapGet("/nacos/v3/client/cs/config", read);
        await app.StartAsync();
        return app;
    }

    private static Task WriteConfigAsync(HttpContext context, string document)
    {
        return context.Response.WriteAsJsonAsync(new { code = 0, data = new { content = document, success = true } });
    }
}
