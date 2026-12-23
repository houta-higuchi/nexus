using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class GatewayTests
{
    public GatewayTests()
    {
    }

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
        await using var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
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
        client.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
        client.DefaultRequestHeaders.Add("Origin", "https://foreign.example");
        Assert.Equal(403, (int)(await client.PostAsync("/bff/logout", null)).StatusCode);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", client.BaseAddress.GetLeftPart(UriPartial.Authority));
        Assert.Equal(401, (int)(await client.PostAsync("/bff/logout", null)).StatusCode);
        client.DefaultRequestHeaders.Clear();
        Assert.Equal(400, (int)(await client.PostAsync("/bff/backchannel-logout",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["logout_token"] = "invalid" }))).StatusCode);
    }

    [Fact]
    public async Task Cache_outage_is_distinct_from_a_permission_denial()
    {
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["Issuer"] = "https://auth.example.org/";
        await using var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        Assert.Equal(503, (int)(await client.GetAsync("/bff/user")).StatusCode);
    }

    [Fact]
    public async Task File_gateway_only_accepts_its_own_origin_and_does_not_inherit_IAM_proxy()
    {
        await using var redis = new Testcontainers.Redis.RedisBuilder().WithImage("redis:7-alpine").Build();
        await redis.StartAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Redis"] = redis.GetConnectionString();
        settings["Site"] = "File";
        settings["File:Home"] = "https://file.example.net/";
        settings["File:Secret"] = Guid.NewGuid().ToString("N");
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Api"] = "https://api.example.org/";
        settings["Issuer"] = "https://auth.example.org/";
        await using var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["File:Home"]!);
        Assert.Equal(401, (int)(await client.GetAsync("/bff/user")).StatusCode);
        Assert.Equal(400, (int)(await client.GetAsync(settings["IAM:Home"] + "bff/user")).StatusCode);
        Assert.Equal(403, (int)(await client.PostAsync("/bff/logout", null)).StatusCode);
    }
}
