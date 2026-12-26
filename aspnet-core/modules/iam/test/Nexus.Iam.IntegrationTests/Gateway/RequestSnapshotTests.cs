using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Authorization;
using Nexus.Iam.HttpApi.Users;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Users;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.Authorization;
using Volo.Abp.DependencyInjection;
using Volo.Abp.DynamicProxy;
using Volo.Abp.Security.Claims;
using Xunit;
using Yarp.ReverseProxy.Forwarder;
using GatewayHost = Nexus.WebGateway.WebGateway;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class RequestSnapshotTests
{
    private const string Users = "/api/iam/users";

    public RequestSnapshotTests()
    {
    }

    [Fact]
    public async Task Thirty_user_list_reads_need_one_gateway_and_one_service_decisionAsync()
    {
        await using var admin = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var probe = new Probe(admin);
        using var gateway = await StartAsync(admin, hosts, probe);
        (await gateway.GetAsync(Users)).EnsureSuccessStatusCode();

        var gatewayBefore = probe.GatewayDecisions;
        var allBefore = probe.AllDecisions;
        probe.RepeatReads = true;
        var page = await gateway.GetFromJsonAsync<JsonElement>(Users + "?userName=reader");
        Assert.Equal("reader", Assert.Single(page.GetProperty("items").EnumerateArray()).GetProperty("userName").GetString());
        Assert.Equal(29, probe.AdditionalReads);
        Assert.Equal(1, probe.GatewayDecisions - gatewayBefore);
        Assert.Equal(2, probe.AllDecisions - allBefore);
    }

    [Fact]
    public async Task Only_a_write_already_authorized_by_the_service_survives_revocationAsync()
    {
        await using var admin = new AdminFixture();
        await using var hosts = new TestEnvironment();
        var probe = new Probe(admin);
        using var gateway = await StartAsync(admin, hosts, probe);
        using var manager = (await admin.LoginAsync("admin", admin.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        const string roles = "/api/iam/roles";
        var reader = (await manager.GetFromJsonAsync<JsonElement>(roles)).EnumerateArray()
            .Single(role => role.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        async Task PermitAsync(bool allow)
        {
            string[] permissions = allow ? ["IAM.Access", "IAM.Users"] : ["IAM.Access"];
            using var change = await manager.PutAsJsonAsync($"{roles}/{reader}", new { permissions });
            change.EnsureSuccessStatusCode();
        }

        async Task<HttpStatusCode> WriteAsync(string name)
        {
            using var response = await gateway.PostAsJsonAsync(Users, new { userName = name, name, password = admin.Password });
            return response.StatusCode;
        }

        (await gateway.GetAsync(Users)).EnsureSuccessStatusCode();
        probe.BeforeService = () => PermitAsync(false);
        Assert.Equal(HttpStatusCode.Forbidden, await WriteAsync("early"));
        Assert.Equal(1, probe.Writes);
        await PermitAsync(true);
        probe.AfterAuthorization = () => PermitAsync(false);
        Assert.Equal(HttpStatusCode.NoContent, await WriteAsync("during"));
        Assert.Equal(HttpStatusCode.Forbidden, await WriteAsync("later"));
        Assert.Equal(2, probe.Writes);
        var users = (await manager.GetFromJsonAsync<JsonElement>(Users)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("userName").GetString()).ToArray();
        Assert.DoesNotContain("early", users);
        Assert.Contains("during", users);
        Assert.DoesNotContain("later", users);
    }

    [Fact]
    public async Task Concurrent_and_aborted_executions_do_not_share_subjects_or_operationsAsync()
    {
        await using var admin = new AdminFixture();
        await admin.StartAsync();
        await admin.GrantAsync("IAM.Users");
        await Inspection.RunAsync<ManagementFixture>(admin.Settings, async fixture =>
        {
            var access = Assert.IsAssignableFrom<IAdminOperationAccess>(fixture.Access);
            const string read = nameof(IUserAppService.GetListAsync);
            const string create = nameof(IUserAppService.CreateAsync);
            var list = typeof(UserController).GetMethod(read)!;
            var write = typeof(UserController).GetMethod(create)!;
            var reader = (await fixture.Users.FindByNameAsync("reader"))!.Id;
            var manager = (await fixture.Users.FindByNameAsync("admin"))!.Id;
            IDisposable As(Guid id) => fixture.Principals.Change(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(AbpClaimTypes.UserId, id.ToString())], "Test")));
            Task RequireAsync(string operation) => access.RequireOperationAsync<IUserAppService>(default, operation: operation);

            using var actor = As(reader);
            foreach (var cancel in new[] { false, true })
            {
                var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                Task? inherited = null;
                using var source = new CancellationTokenSource();
                var first = access.ExecuteEndpointAsync<bool>(list, null, source.Token, async () =>
                {
                    await RequireAsync(read);
                    await Assert.ThrowsAsync<AbpAuthorizationException>(() => RequireAsync(create));
                    using (As(manager))
                        await Assert.ThrowsAsync<AbpAuthorizationException>(() => RequireAsync(read));

                    inherited = Task.Run(async () =>
                    {
                        await resume.Task;
                        // A captured execution context must not hold the exited list scope.
                        await RequireAsync(create);
                    });

                    var writing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    var readChecked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    async Task ConcurrentWriteAsync()
                    {
                        using var other = As(manager);
                        await access.ExecuteEndpointAsync(write, null, default, async () =>
                        {
                            await RequireAsync(create);
                            writing.SetResult();
                            await readChecked.Task;
                            await Assert.ThrowsAsync<AbpAuthorizationException>(() => RequireAsync(read));
                            return true;
                        });
                    }

                    var concurrent = ConcurrentWriteAsync();
                    await Task.WhenAny(writing.Task, concurrent);
                    try
                    {
                        await RequireAsync(read);
                    }
                    finally
                    {
                        readChecked.SetResult();
                    }
                    await concurrent;
                    if (!cancel) throw new InvalidOperationException("aborted");
                    source.Cancel();
                    await access.RequireOperationAsync<IUserAppService>(source.Token, operation: read);
                    return true;
                });

                if (cancel) await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
                else Assert.Equal("aborted", (await Assert.ThrowsAsync<InvalidOperationException>(() => first)).Message);
                resume.SetResult();
                await inherited!;
                await RequireAsync(create);
            }
        });
    }

    private static async Task<HttpClient> StartAsync(AdminFixture admin, TestEnvironment hosts, Probe probe)
    {
        var credential = GatewayLogin.ConfigureCredential(admin.Settings);
        var redis = await hosts.StartRedisAsync();
        admin.Settings["ConnectionStrings:AuthorizationRedis"] = redis.GetConnectionString();
        await admin.StartAsync(configureApi: probe.Configure);
        await admin.GrantAsync("IAM.Users");
        using var auth = admin.Auth();
        await admin.LoginSessionAsync(auth, "reader");
        var config = new ConfigurationBuilder().AddConfiguration(admin.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["IAM:Api"] = "https://api.example.org/", ["IAM:GatewayCredential"] = credential
            }).Build();
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
            {
                s.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = admin.IssuerHandler());
                s.AddSingleton<IForwarderHttpClientFactory>(probe);
            }));
        await hosts.StartHostAsync(app);
        var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["IAM:Home"]!);
        gateway.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(gateway, auth, "iam-web"));
        gateway.DefaultRequestHeaders.Add("X-Nexus-CSRF", "1");
        gateway.DefaultRequestHeaders.Add("Origin", gateway.BaseAddress.GetLeftPart(UriPartial.Authority));
        return gateway;
    }

    private sealed class Probe : AbpInterceptor, IForwarderHttpClientFactory, IAsyncActionFilter
    {
        private readonly AdminFixture admin;
        public int Writes;
        public int GatewayDecisions;
        public int AllDecisions;
        public int AdditionalReads;
        public bool RepeatReads;
        public Func<Task>? BeforeService;
        public Func<Task>? AfterAuthorization;

        public Probe(AdminFixture admin)
        {
            this.admin = admin;
        }

        public void Configure(IServiceCollection services)
        {
            services.Configure<MvcOptions>(options => options.Filters.Add(this));
            services.AddSingleton(this);
            services.OnRegistered(context =>
            {
                if (context is OnServiceRegistredContext registration && registration.ServiceType == typeof(IAdminDecision))
                    context.Interceptors.TryAdd<Probe>();
            });
        }

        public override async Task InterceptAsync(IAbpMethodInvocation invocation)
        {
            Interlocked.Increment(ref AllDecisions);
            await invocation.ProceedAsync();
        }

        public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            if (context.HttpContext.Request.Path == Users && context.HttpContext.Request.Method == "POST"
                && Interlocked.Exchange(ref AfterAuthorization, null) is { } change)
                await change();
            if (RepeatReads && context.Controller is IUserAppService users)
            {
                for (var i = 0; i < 29; i++)
                {
                    var page = await users.GetListAsync("reader", 1, 1, context.HttpContext.RequestAborted);
                    Assert.Equal("reader", Assert.Single(page.Items).UserName);
                    AdditionalReads++;
                }
            }
            await next();
        }

        public HttpMessageInvoker CreateClient(ForwarderHttpClientContext context) =>
            new HttpMessageInvoker(new Forwarder(this, admin.ApiHandler()));

        private sealed class Forwarder : DelegatingHandler
        {
            private readonly Probe probe;

            public Forwarder(Probe probe, HttpMessageHandler inner) : base(inner)
            {
                this.probe = probe;
            }

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
            {
                if (request.RequestUri!.AbsolutePath == "/authorization/v1/decisions")
                    Interlocked.Increment(ref probe.GatewayDecisions);
                if (request.RequestUri.AbsolutePath == Users && request.Method == HttpMethod.Post)
                {
                    Interlocked.Increment(ref probe.Writes);
                    if (Interlocked.Exchange(ref probe.BeforeService, null) is { } change) await change();
                }
                return await base.SendAsync(request, ct);
            }
        }
    }
}
