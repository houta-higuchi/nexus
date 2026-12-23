using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Options;
using Nexus.Integration.TestBase.Fixtures;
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
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var settings = environment.Settings;
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["IAM:Api"] = "https://api.example.org/";
        settings["Issuer"] = "https://auth.example.org/";
        var assets = Path.Combine(AppContext.BaseDirectory, "TestData", "Desk");
        var app = await GatewayHost.CreateAsync(["--environment=Testing", "--webroot=" + assets], settings, web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        const string header = "X-Correlation-Id";
        var external = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add(header, external);
        using var page = await client.GetAsync("/index.html");
        page.EnsureSuccessStatusCode();
        var pageId = Assert.Single(page.Headers.GetValues(header));
        Assert.NotEqual(external, pageId);
        using var foreign = await client.GetAsync("https://foreign.example/index.html");
        Assert.Equal(400, (int)foreign.StatusCode);
        Assert.NotEqual(pageId, Assert.Single(foreign.Headers.GetValues(header)));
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
    public async Task Gateway_rejects_an_invalid_cache_configuration_at_startupAsync()
    {
        await using var environment = new TestEnvironment();
        var settings = environment.Settings;
        settings["ConnectionStrings:Redis"] = "localhost,connectTimeout=hidden";
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["Issuer"] = "https://auth.example.org/";
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        var error = await Assert.ThrowsAsync<OptionsValidationException>(() => environment.StartHostAsync(app));
        Assert.Contains("ConnectionStrings:Redis", error.Message);
        Assert.DoesNotContain("hidden", error.ToString());
    }

    [Fact]
    public async Task Cache_outage_is_distinct_from_a_permission_denial()
    {
        await using var environment = new TestEnvironment();
        var settings = environment.Settings;
        settings["ConnectionStrings:Redis"] = "127.0.0.1:1,connectRetry=0,connectTimeout=500";
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Secret"] = Guid.NewGuid().ToString("N");
        settings["Issuer"] = "https://auth.example.org/";
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["IAM:Home"]!);
        using var response = await client.GetAsync("/bff/user");
        Assert.Equal(503, (int)response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Single(response.Headers.GetValues("X-Correlation-Id"));
    }

    [Fact]
    public async Task File_gateway_only_accepts_its_own_origin_and_does_not_inherit_IAM_proxy()
    {
        await using var environment = new TestEnvironment();
        await environment.StartRedisAsync();
        var settings = environment.Settings;
        settings["Site"] = "File";
        settings["File:Home"] = "https://file.example.net/";
        settings["File:Secret"] = Guid.NewGuid().ToString("N");
        settings["IAM:Home"] = "https://iam.example.org/";
        settings["IAM:Api"] = "https://api.example.org/";
        settings["Issuer"] = "https://auth.example.org/";
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], settings, web => web.UseTestServer());
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["File:Home"]!);
        Assert.Equal(401, (int)(await client.GetAsync("/bff/user")).StatusCode);
        Assert.Equal(400, (int)(await client.GetAsync(settings["IAM:Home"] + "bff/user")).StatusCode);
        Assert.Equal(403, (int)(await client.PostAsync("/bff/logout", null)).StatusCode);
    }
}
