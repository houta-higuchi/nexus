using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Integration.TestBase.Fixtures;
using Yarp.ReverseProxy.Forwarder;
using System.Net;
using System.Net.Http.Json;
using System.Net.Http.Headers;
using Nexus.HttpClients.Authorization;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Iam.Roles;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Machines;

public sealed class FactoryGatewayTests
{
    private const string Machines = "/api/iam/machines";
    private const string Organizations = "/api/iam/organizations";

    public FactoryGatewayTests()
    {
    }

    [Fact]
    public async Task Only_factory_machines_bind_to_an_existing_factory_at_registration()
    {
        await using var fixture = new AdminFixture();
        using var admin = await AdminAsync(fixture);
        var first = await OrganizationAsync(admin, "一厂");
        var department = await OrganizationAsync(admin, "财务部", "部门");
        Task<HttpResponseMessage> RegisterAsync(string kind, Guid? organizationId = null) =>
            admin.PostAsJsonAsync(Machines, new
            {
                clientId = kind, name = "上报", kind, organizationId, roleIds = Array.Empty<Guid>(),
                application = "IAM", enabled = true
            });
        foreach (var kind in new[] { "factoryGateway", "device" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(kind)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(kind, Guid.NewGuid())).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync(kind, department)).StatusCode);
            (await RegisterAsync(kind, first)).EnsureSuccessStatusCode();
        }
        Assert.Equal(HttpStatusCode.BadRequest, (await RegisterAsync("service", first)).StatusCode);
        var registered = (await admin.GetFromJsonAsync<JsonElement>(Machines)).GetProperty("items");
        Assert.Equal(2, registered.GetArrayLength());
        Assert.All(registered.EnumerateArray(), item => Assert.Equal(first, item.GetProperty("organizationId").GetGuid()));
    }

    [Fact]
    public async Task Each_factory_report_requires_the_bound_organization_trusted_device_and_a_current_role()
    {
        await using var fixture = new AdminFixture();
        string Executor(string stage)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var prefix = $"Authorization:MachineExecutors:{stage}:";
            fixture.Settings[prefix + "Application"] = "File";
            fixture.Settings[prefix + "Stage"] = stage;
            fixture.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            return token;
        }
        var gatewayCredential = Executor("gateway");
        var serviceCredential = Executor("service");
        using var admin = await AdminAsync(fixture);
        var first = await OrganizationAsync(admin, "一厂");
        var second = await OrganizationAsync(admin, "二厂");
        using var publisher = ManifestTests.Publisher(fixture, "release", "Factory", "File");
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0",
             "features":[{"code":"Factory.Report","name":"检测上报"},{"code":"Factory.Delete","name":"删除"}],"resources":[],
             "apis":[{"code":"Report.Send","name":"检测数据","operation":"Report.Send",
               "mode":"service","subjects":["factoryGateway","device"],"enabled":true,"uses":[],
               "linkedFeatures":"Factory.Report","routes":[{"method":"POST","path":"/api/reports"}]},
              {"code":"Report.Upload","name":"检测附件","operation":"Report.Upload",
               "mode":"service","subjects":["factoryGateway"],"enabled":true,"uses":[],
               "linkedFeatures":"Factory.Report","routes":[{"method":"POST","path":"/api/attachments"}]},
              {"code":"Report.Delete","name":"删除检测","operation":"Report.Delete",
               "mode":"service","subjects":["factoryGateway"],"enabled":true,"uses":[],
               "linkedFeatures":"Factory.Delete","routes":[{"method":"DELETE","path":"/api/reports"}]}]}
            """);
        using var receipt = await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/Factory/manifest", manifest);
        var catalog = await receipt.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonElement>();
        var catalogRevision = catalog.GetProperty("revision").GetString()!;
        await fixture.GrantAsync("File.Access");
        var role = await ReaderAsync(admin);
        var path = $"/api/iam/roles/{role}/features/File";
        var revision = (await admin.GetFromJsonAsync<JsonElement>(path)).GetProperty("revision").GetString()!;
        (await admin.PutAsJsonAsync(path, new
        {
            revision, features = new[] { "Factory.Report" }, machineSubjects = new[] { "factoryGateway", "device" }
        })).EnsureSuccessStatusCode();
        using var auth = fixture.Auth();
        async Task<string> TokenAsync(string clientId, string kind)
        {
            var secret = await SecretAsync(await admin.PostAsJsonAsync(Machines, new
            {
                name = clientId, clientId, kind, application = "IAM", organizationId = first,
                enabled = true, roleIds = new[] { role }
            }));
            return await AccessTokenAsync(auth, clientId, secret, "File");
        }
        var token = await TokenAsync("gateway-one", "factoryGateway");
        var machine = Assert.Single((await admin.GetFromJsonAsync<JsonElement>(Machines)).GetProperty("items").EnumerateArray());
        var id = machine.GetProperty("id").GetGuid();

        await using var hosts = new TestEnvironment();
        await hosts.StartRedisAsync();
        using var authority = fixture.Api();
        authority.BaseAddress = new Uri("https://iam.example.org/");
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var target = builder.Build();
        var requests = 0;
        var devices = new Dictionary<string, Guid> { ["sensor-1"] = first, ["sensor-2"] = second, ["sensor-3"] = first };
        await using var storage = new FileStream(Path.GetTempFileName(), FileMode.Open, FileAccess.ReadWrite,
            FileShare.Read, 4096, FileOptions.Asynchronous | FileOptions.DeleteOnClose);
        async Task ReceiveAsync(HttpContext context, string operation)
        {
            requests++;
            var request = context.Request;
            var proof = AuthenticationHeaderValue.TryParse(request.Headers.Authorization, out var bearer) &&
                bearer.Scheme == "Bearer" ? bearer.Parameter : null;
            var organization = Guid.Parse(request.Query["organization"]!);
            var device = request.Query["device"].ToString();
            var result = await MachineAuthorization.AuthorizeReportAsync(authority, serviceCredential,
                proof ?? "", "File", operation, operation, catalogRevision, organization, device,
                (code, _) => Task.FromResult<Guid?>(devices.TryGetValue(code, out var owner) ? owner : null),
                context.RequestAborted);
            if (result == 200) await request.Body.CopyToAsync(storage, context.RequestAborted);
            context.Response.StatusCode = result;
        }
        target.MapPost("/api/reports", (HttpContext context) => ReceiveAsync(context, "Report.Send"));
        target.MapPost("/api/attachments", (HttpContext context) => ReceiveAsync(context, "Report.Upload"));
        target.MapDelete("/api/reports", (HttpContext context) => ReceiveAsync(context, "Report.Delete"));
        await hosts.StartHostAsync(target);
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Site"] = "File", ["File:Home"] = "https://factory.example.org/", ["File:Api"] = "https://file.example.org/",
                ["File:MachineAuthority"] = "https://iam.example.org/", ["File:GatewayCredential"] = gatewayCredential,
                ["File:AllowAnonymousUpload"] = "true"
            }).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s =>
                s.AddSingleton<IForwarderHttpClientFactory>(new Services(fixture, target))));
        await hosts.StartHostAsync(app);
        using var gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        using var direct = target.GetTestClient();
        Task<HttpResponseMessage> SendAsync(HttpClient client, Guid organization, string device,
            string route = "reports", string payload = "denied") =>
            client.PostAsync($"/api/{route}?organization={organization:D}&device={device}", new StringContent(payload));
        gateway.DefaultRequestHeaders.Add("X-Nexus-Subject-Proof", token);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(gateway, first, "sensor-1", "attachments")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(gateway, first, "sensor-1")).StatusCode);
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.DeleteAsync("/api/reports")).StatusCode);
        Assert.Equal(0, requests);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(direct, first, "sensor-1")).StatusCode);
        (await SendAsync(gateway, first, "sensor-1", payload: "ok")).EnsureSuccessStatusCode();
        (await SendAsync(gateway, first, "sensor-1", "attachments", "file")).EnsureSuccessStatusCode();
        var audit = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(audit!, row => row.GetProperty("action").GetString() == "MachineAllowed" &&
            row.GetProperty("actor").GetString() == $"machine:{id:D}" && row.GetProperty("target").GetString() == "Report.Send" &&
            row.GetProperty("after").GetString() is { } detail && detail.Contains("sensor-1") && detail.Contains(first.ToString("D")));
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, second, "sensor-2")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, first, "sensor-2")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, first, "unknown")).StatusCode);
        Assert.Equal(403, await MachineAuthorization.AuthorizeAsync(authority, serviceCredential, token,
            "File", "Report.Send", "Report.Send", catalogRevision, default));

        var deviceToken = await TokenAsync("sensor-1", "device");
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", deviceToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, first, "sensor-3")).StatusCode);
        (await SendAsync(gateway, first, "sensor-1", payload: "own")).EnsureSuccessStatusCode();

        (await admin.PutAsJsonAsync($"{Machines}/{id}", new
        {
            version = machine.GetProperty("version").GetInt64(), enabled = true, roleIds = Array.Empty<Guid>()
        })).EnsureSuccessStatusCode();
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", token);
        var before = requests;
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, first, "sensor-1")).StatusCode);
        Assert.Equal(before, requests);
        direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(direct, first, "sensor-1")).StatusCode);
        (await admin.PutAsJsonAsync($"{Organizations}/{first}/disable", new { version = 1 })).EnsureSuccessStatusCode();
        gateway.DefaultRequestHeaders.Authorization = new("Bearer", deviceToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, first, "sensor-1")).StatusCode);
        storage.Position = 0;
        using var reader = new StreamReader(storage);
        Assert.Equal("okfileown", await reader.ReadToEndAsync());
    }

    [Fact]
    public async Task A_delegated_manager_cannot_bind_or_change_another_factory_gateway()
    {
        await using var fixture = new AdminFixture();
        using var admin = await AdminAsync(fixture);
        var first = await OrganizationAsync(admin, "一厂");
        var second = await OrganizationAsync(admin, "二厂");
        await fixture.GrantAsync("IAM.Organizations", "IAM.Clients", "IAM.Roles");
        var reader = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var scope = new SetDelegationInput([], [first], [], [], ["IAM"], [], null, null, 0);
        (await admin.PutAsJsonAsync($"/api/iam/delegations/{reader}", scope)).EnsureSuccessStatusCode();
        using var manager = (await fixture.LoginAsync()).Api;
        Task<HttpResponseMessage> RegisterAsync(HttpClient user, string clientId, Guid organizationId) =>
            user.PostAsJsonAsync(Machines, new
            {
                clientId, name = clientId, kind = "factoryGateway", organizationId, roleIds = Array.Empty<Guid>(),
                application = "IAM", enabled = true
            });
        (await RegisterAsync(admin, "two", second)).EnsureSuccessStatusCode();
        var id = (await admin.GetFromJsonAsync<JsonElement>(Machines)).GetProperty("items")[0].GetProperty("id").GetGuid();
        Assert.Equal(HttpStatusCode.Forbidden, (await RegisterAsync(manager, "outside", second)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PutAsJsonAsync($"{Machines}/{id}", new
        {
            version = 1, roleIds = Array.Empty<Guid>(), enabled = false
        })).StatusCode);
        (await RegisterAsync(manager, "one", first)).EnsureSuccessStatusCode();
        var visible = await manager.GetFromJsonAsync<JsonElement>(Machines);
        Assert.Equal(1, visible.GetProperty("total").GetInt32());
        Assert.Equal(first, visible.GetProperty("items")[0].GetProperty("organizationId").GetGuid());
    }

    private static async Task<HttpClient> AdminAsync(AdminFixture fixture)
    {
        await fixture.StartAsync();
        await Inspection.RunAsync<IdentityFixture>(fixture.Settings, services =>
            services.Permissions.SeedAsync("R", "系统管理员", ["IAM.Organizations"]));
        return (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
    }

    private static async Task<Guid> OrganizationAsync(HttpClient admin, string name, string kind = "工厂")
    {
        (await admin.PostAsJsonAsync(Organizations, new { name, kind })).EnsureSuccessStatusCode();
        return (await admin.GetFromJsonAsync<JsonElement>(Organizations)).GetProperty("items").EnumerateArray().ToArray()
            .Single(o => o.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
    }
}
