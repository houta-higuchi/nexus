using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Xunit;

public class GatewayTests
{
    [Fact]
    public async Task Gateway_rejects_foreign_domains_and_returns()
    {
        await using var redis = new Testcontainers.Redis.RedisBuilder().WithImage("redis:7-alpine").Build();
        await redis.StartAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Redis"] = redis.GetConnectionString();
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["IAM:Api"] = "https://api.example.org/";
        settings["Issuer"] = "https://auth.example.org/";
        await using var app = WebGateway.Create(["--environment=Testing"], settings, web => web.UseTestServer());
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        Assert.Equal(400, (int)(await client.GetAsync("https://foreign.example/bff/login")).StatusCode);
        foreach (var target in new[] { "https://external.invalid", "//evil", "/\\evil", "/%2fhost" })
            Assert.Equal(400, (int)(await client.GetAsync("/bff/login?returnUrl=" + Uri.EscapeDataString(target))).StatusCode);
        Assert.Equal(401, (int)(await client.GetAsync("/bff/user")).StatusCode);
        Assert.Equal(401, (int)(await client.GetAsync("/api/users")).StatusCode);
        Assert.Equal(400, (int)(await client.GetAsync("/api/https://foreign.example/users")).StatusCode);
        Assert.Equal(403, (int)(await client.PostAsync("/bff/logout", null)).StatusCode);
    }
}
