using System.Net;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Integration.TestBase.Observability;
using Xunit;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class SiteSessionTests
{
    public SiteSessionTests()
    {
    }

    [Fact]
    public async Task One_login_issues_independent_IAM_and_File_ticketsAsync()
    {
        await using var admin = new AdminFixture();
        await admin.StartAsync();
        await admin.GrantAsync("File.Access", "File.Workbench");
        using var auth = admin.Auth();
        await admin.LoginSessionAsync(auth, "reader");

        await using var receiver = await OtlpReceiver.StartAsync();
        await using var hosts = new TestEnvironment();
        var sessionStore = await hosts.StartRedisAsync();
        async Task<HttpClient> StartSiteAsync(string site)
        {
            var telemetry = new ConfigurationManager();
            receiver.Configure(telemetry, site == "IAM" ? "nexus-iam-gateway" : "nexus-file-gateway");
            var config = new ConfigurationBuilder().AddConfiguration(telemetry).AddConfiguration(admin.Settings)
                .AddConfiguration(hosts.Settings)
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Site"] = site }).Build();
            var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
                web.UseTestServer().ConfigureServices(s => s.ConfigureAll<OpenIdConnectOptions>(
                    options => options.BackchannelHttpHandler = admin.IssuerHandler())));
            await hosts.StartHostAsync(app);
            var client = app.GetTestClient();
            client.BaseAddress = new Uri(config[site + ":Home"]!);
            return client;
        }

        using var iam = await StartSiteAsync("IAM");
        using var file = await StartSiteAsync("File");
        var iamCookie = await GatewayLogin.SignInAsync(iam, auth, "iam-web");
        var fileCookie = await GatewayLogin.SignInAsync(file, auth, "file-web");

        static async Task<HttpStatusCode> StatusAsync(HttpClient site, string cookie, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Add("Cookie", cookie);
            using var response = await site.SendAsync(request);
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.OK, await StatusAsync(iam, iamCookie, "/bff/user"));
        Assert.Equal(HttpStatusCode.OK, await StatusAsync(file, fileCookie, "/bff/user/workbench"));
        Assert.Equal(HttpStatusCode.NotFound, await StatusAsync(file, fileCookie, "/api/iam/sessions"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(iam,
            "__Host-Nexus.iam-web=" + fileCookie.Split('=', 2)[1], "/bff/user"));
        Assert.Equal(HttpStatusCode.Unauthorized, await StatusAsync(file,
            "__Host-Nexus.file-web=" + iamCookie.Split('=', 2)[1], "/bff/user"));

        await sessionStore.StopAsync();
        Assert.Equal(HttpStatusCode.ServiceUnavailable, await StatusAsync(iam, iamCookie, "/bff/user"));

        foreach (var name in new[] { "nexus-iam-gateway", "nexus-file-gateway" })
        {
            await receiver.WaitAsync(() => receiver.Traces.Any(r =>
                r.Resource.Attributes.Any(a => a.Key == "service.name" && a.Value.Text == name) &&
                r.Scopes.SelectMany(s => s.Spans).Any(s => s.Kind == 2 &&
                    s.Attributes.Any(a => a.Key == "http.response.status_code" && a.Value.Integer == 200))), 30);
        }
    }
}
