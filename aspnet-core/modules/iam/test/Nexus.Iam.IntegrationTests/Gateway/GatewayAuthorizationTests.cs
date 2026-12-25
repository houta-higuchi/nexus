using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Security.Claims;
using Nexus.Iam.Authorization;
using Nexus.Iam.Users;
using Volo.Abp.Application.Services;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using Yarp.ReverseProxy.Forwarder;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class GatewayAuthorizationTests
{
    private const string Users = "/api/iam/users";

    public GatewayAuthorizationTests()
    {
    }

    [Fact]
    public async Task Unauthorized_and_unregistered_requests_never_reach_the_users_api()
    {
        await using var admin = new AdminFixture();
        var credential = GatewayLogin.ConfigureCredential(admin.Settings);
        await admin.StartAsync();
        using var auth = admin.Auth();
        await admin.LoginSessionAsync(auth, "reader");
        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        var config = new ConfigurationBuilder().AddConfiguration(admin.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IAM:Api"] = "https://api.example.org/", ["IAM:GatewayCredential"] = credential
            }).Build();
        var target = new Target(admin);
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = admin.IssuerHandler());
                s.AddSingleton<IForwarderHttpClientFactory>(target);
            }));
        await hosts.StartHostAsync(app);
        using var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["IAM:Home"]!);
        Assert.Equal(HttpStatusCode.Unauthorized, (await gateway.GetAsync(Users)).StatusCode);
        var ticket = await GatewayLogin.SignInAsync(gateway, auth, "iam-web");
        gateway.DefaultRequestHeaders.Add("Cookie", ticket);
        gateway.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", "admin");
        gateway.DefaultRequestHeaders.Add("X-Nexus-Operation", "IAM.Audit");
        gateway.DefaultRequestHeaders.Add("X-Nexus-Permissions", "IAM.Users");
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Users)).StatusCode);
        Assert.Equal(0, target.BusinessRequests);
        var beforeConflict = target.Directories;
        target.Conflicts = 1;
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Users)).StatusCode);
        Assert.Equal(beforeConflict + 1, target.Directories);
        target.Conflicts = 2;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await gateway.GetAsync(Users)).StatusCode);
        Assert.Equal(beforeConflict + 2, target.Directories);
        Assert.Equal(HttpStatusCode.NotFound, (await gateway.GetAsync(Users + "/unknown")).StatusCode);
        Assert.Equal(0, target.BusinessRequests);

        await admin.GrantAsync("IAM.Users");
        var decisions = target.Decisions;
        var directories = target.Directories;
        var page = await gateway.GetFromJsonAsync<JsonElement>(Users + "?userName=reader");
        Assert.Equal("reader", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("userName").GetString());
        Assert.Equal(1, target.BusinessRequests);

        Assert.Equal(directories, target.Directories);
        Assert.Equal(decisions + 1, target.Decisions);
        target.FailDecision = true;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await gateway.GetAsync(Users)).StatusCode);
        target.FailDecision = false;
        config["IAM:GatewayCredential"] = null;
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await gateway.GetAsync(Users)).StatusCode);
        config["IAM:GatewayCredential"] = credential;
        Assert.Equal(1, target.BusinessRequests);

        await Inspection.RunAsync<IdentityFixture>(admin.Settings, async fixture =>
        {
            var user = (await fixture.Users.FindByNameAsync("reader"))!;
            Assert.True((await fixture.Users.RemoveFromRoleAsync(user, "Reader")).Succeeded);
        });
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync(Users)).StatusCode);
        Assert.Equal(1, target.BusinessRequests);
    }

    [Fact]
    public async Task Direct_calls_require_the_actual_operation_and_its_contract_declaration()
    {
        await using var admin = new AdminFixture();
        await admin.StartAsync();
        using var api = (await admin.LoginAsync()).Api;
        api.DefaultRequestHeaders.Add("X-Nexus-Permissions", "IAM.Users");
        api.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", "admin");
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync(Users)).StatusCode);
        await Inspection.RunAsync<ManagementFixture>(admin.Settings, async fixture =>
        {
            var reader = (await fixture.Users.FindByNameAsync("reader"))!;
            using var actor = fixture.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, reader.Id.ToString()), new Claim("permission", "IAM.Users")], "Test")));
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => fixture.UserService.GetListAsync(null, 1, 20));
        });

        await admin.GrantAsync("IAM.Users");
        await Inspection.RunAsync<ManagementFixture>(admin.Settings, async fixture =>
        {
            var reader = (await fixture.Users.FindByNameAsync("reader"))!;
            using var actor = fixture.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, reader.Id.ToString())], "Test")));
            Assert.NotEmpty((await fixture.UserService.GetListAsync(null, 1, 20)).Items);
            var authorization = Assert.IsAssignableFrom<IAdminOperationAccess>(fixture.Access);
            await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
                authorization.RequireOperationAsync<IUndeclaredUsers>(default, operation: nameof(IUserAppService.GetListAsync)));
        });

        Assert.Equal(HttpStatusCode.OK, (await api.GetAsync(Users)).StatusCode);
        api.DefaultRequestHeaders.Add("X-Nexus-Operation", "IAM.User.Create");
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync(Users)).StatusCode);
    }

    [Fact]
    public async Task Gateway_protocol_binds_the_caller_subject_directory_and_operation()
    {
        await using var admin = new AdminFixture();
        var credential = GatewayLogin.ConfigureCredential(admin.Settings);
        await admin.StartAsync();
        await admin.GrantAsync("IAM.Users");
        using var user = (await admin.LoginAsync()).Api;
        const string routes = "/authorization/v1/applications/IAM/routes";
        Assert.Equal(HttpStatusCode.Unauthorized, (await user.GetAsync(routes)).StatusCode);

        using var caller = admin.Api();
        caller.DefaultRequestHeaders.Authorization = new("Bearer", credential);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await caller.GetAsync("/authorization/v1/applications/File/routes")).StatusCode);
        var catalog = await caller.GetFromJsonAsync<JsonElement>(routes);
        var api = Assert.Single(catalog.GetProperty("apis").EnumerateArray(), entry =>
            entry.GetProperty("routes").EnumerateArray().Any(route =>
                route.GetProperty("method").GetString() == "GET" && route.GetProperty("path").GetString() == Users));
        var code = api.GetProperty("code").GetString()!;
        Assert.Equal("IAM.User.List", code);
        Assert.Contains(catalog.GetProperty("apis").EnumerateArray(),
            item => item.GetProperty("operation").GetString() == "IAM.Client.Rotate");
        var current = catalog.GetProperty("revision").GetString()!;
        const string path = "/authorization/v1/decisions";
        Task<HttpResponseMessage> Decide(string revision, string operation) => caller.PostAsJsonAsync(path, new
        {
            schemaVersion = "1.0", application = "IAM", stage = "gateway", api = code, operation, revision,
            mode = "user", capabilities = Array.Empty<string>()
        });

        Assert.Equal(HttpStatusCode.Unauthorized, (await Decide(current, code)).StatusCode);
        caller.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", user.DefaultRequestHeaders.Authorization!.Parameter);
        Assert.Equal(HttpStatusCode.Conflict, (await Decide("stale", code)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Decide(current, "IAM.User.Create")).StatusCode);
        var first = await (await Decide(current, code)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var second = await (await Decide(current, code)).EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        Assert.NotEqual(first.GetProperty("decisionId").GetString(), second.GetProperty("decisionId").GetString());
        Assert.Equal(first.GetProperty("snapshot").GetString(), second.GetProperty("snapshot").GetString());
        Assert.Empty(first.GetProperty("plans").EnumerateArray());

        using var invalid = await caller.PostAsJsonAsync(path, new
        {
            schemaVersion = "1.0", application = "IAM", stage = "gateway", api = code, operation = code,
            revision = current, mode = "user", capabilities = Array.Empty<string>(), userId = "admin"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    private interface IUndeclaredUsers : IApplicationService
    {
        Task GetListAsync();
    }

    internal sealed class Target : IForwarderHttpClientFactory
    {
        private readonly AdminFixture admin;
        public int BusinessRequests;
        public int Decisions;
        public int Conflicts;
        public int Directories;
        public bool FailDecision;

        public Target(AdminFixture admin)
        {
            this.admin = admin;
        }

        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
            new HttpMessageInvoker(new Counter(this, admin.ApiHandler()));

        private sealed class Counter : DelegatingHandler
        {
            private readonly Target target;

            public Counter(Target target, HttpMessageHandler inner) : base(inner)
            {
                this.target = target;
            }

            protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                if (request.RequestUri!.AbsolutePath == "/authorization/v1/applications/IAM/routes")
                    Interlocked.Increment(ref target.Directories);
                if (request.RequestUri.AbsolutePath == "/authorization/v1/decisions")
                {
                    Interlocked.Increment(ref target.Decisions);
                    if (target.Conflicts > 0)
                    {
                        target.Conflicts--;
                        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Conflict)
                        {
                            Content = JsonContent.Create(new { code = "Revision", correlationId = "probe" })
                        });
                    }
                }
                if (target.FailDecision && request.RequestUri!.AbsolutePath == "/authorization/v1/decisions")
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = JsonContent.Create(new { code = "Caller", correlationId = "probe" })
                    });
                if (request.RequestUri!.AbsolutePath.StartsWith("/api/", StringComparison.OrdinalIgnoreCase))
                    Interlocked.Increment(ref target.BusinessRequests);
                return base.SendAsync(request, ct);
            }
        }
    }
}
