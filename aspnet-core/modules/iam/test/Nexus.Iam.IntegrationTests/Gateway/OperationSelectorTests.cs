using System.IO.Pipelines;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.HttpClients.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using Nexus.Integration.TestBase.Fixtures;
using Xunit;
using Yarp.ReverseProxy.Forwarder;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class OperationSelectorTests : IAsyncLifetime
{
    private const string Publish = "/authorization/v1/applications/File/modules/Example/manifest";
    private readonly AdminFixture fixture = new AdminFixture();
    private readonly TestEnvironment hosts = new TestEnvironment();
    private readonly JsonElement manifest = JsonSerializer.Deserialize<JsonElement>("""
        {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0","resources":[],
         "features":[{"code":"Move","name":"移动"},{"code":"Delete","name":"删除"},
                     {"code":"Transfer","name":"文件传输"},{"code":"Manage","name":"管理"}],
         "apis":[
          {"code":"Batch.Move","name":"移动","operation":"Move","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Move","routes":[
             {"method":"POST","path":"/api/batch/{op}","selector":{"source":"path","name":"op","value":"Move"}},
             {"method":"POST","path":"/api/query","selector":{"source":"query","name":"op","value":"Move"}},
             {"method":"POST","path":"/api/json","selector":{"source":"json","name":"op","value":"Move","maxBytes":32}}]},
          {"code":"Batch.Delete","name":"删除","operation":"Delete","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Delete","routes":[
             {"method":"POST","path":"/api/batch/{op}","selector":{"source":"path","name":"op","value":"Delete"}},
             {"method":"POST","path":"/api/query","selector":{"source":"query","name":"op","value":"Delete"}},
             {"method":"POST","path":"/api/json","selector":{"source":"json","name":"op","value":"Delete","maxBytes":32}}]},
          {"code":"Example.List","name":"List","operation":"List","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Manage","routes":[{"method":"GET","path":"/api/files"}]},
          {"code":"Example.Upload","name":"Upload","operation":"Upload","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Transfer","routes":[{"method":"POST","path":"/api/files"}]},
          {"code":"Example.Operations","name":"Operations","operation":"Operations","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Manage","routes":[{"method":"GET","path":"/api/files/operations"}]},
          {"code":"Example.Detail","name":"Detail","operation":"Detail","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Transfer","routes":[{"method":"GET","path":"/api/files/{id}","parameterTypes":{"id":"uuid"}}]},
          {"code":"Example.Pause","name":"Pause","operation":"Pause","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Manage","routes":[{"method":"POST","path":"/api/tasks/{id:guid}/{op}","selector":{"source":"path","name":"op","value":"pause"}}]},
          {"code":"Example.Retry","name":"Retry","operation":"Retry","mode":"service","subjects":["service"],
           "enabled":true,"uses":[],"linkedFeatures":"Transfer","routes":[{"method":"POST","path":"/api/tasks/{id:guid}/{op}","selector":{"source":"path","name":"op","value":"retry"}}]}]}
        """);
    private JsonElement deployedApis;
    private HttpClient gateway = null!;
    private HttpClient direct = null!;
    private HttpClient authority = null!;
    private readonly TaskCompletionSource uploadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    private int arrivals;
    private readonly List<string> completed = new List<string>();

    public OperationSelectorTests()
    {
    }

    public async Task InitializeAsync()
    {
        string Executor(string stage)
        {
            var key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var prefix = $"Authorization:MachineExecutors:{stage}:";
            fixture.Settings[prefix + "Application"] = "File";
            fixture.Settings[prefix + "Stage"] = stage;
            fixture.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            return key;
        }
        var gatewayCredential = Executor("gateway");
        var serviceCredential = Executor("service");
        await fixture.StartAsync();
        using var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Example", "File");
        (await publisher.PutAsJsonAsync(Publish, manifest)).EnsureSuccessStatusCode();
        await fixture.GrantAsync("File.Access");
        var role = await ReaderAsync(admin);
        await PermitAsync(admin, role, "IAM");
        await PermitAsync(admin, role, "File", "Move", "Transfer");
        var secret = await SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "批处理", clientId = "batch", kind = "service", application = "IAM", enabled = true, roleIds = new[] { role }
        }));
        using var auth = fixture.Auth();
        var token = await AccessTokenAsync(auth, "batch", secret, "File");

        await hosts.StartRedisAsync();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        var target = builder.Build();
        deployedApis = manifest.GetProperty("apis");
        authority = fixture.Api();
        authority.BaseAddress = new Uri("https://iam.example.org/");
        target.MapPost("/api/batch/{op}", (Delegate)ExecuteAsync);
        target.MapPost("/api/query", (Delegate)ExecuteAsync);
        target.MapPost("/api/json", (Delegate)ExecuteAsync);
        target.MapGet("/api/files", (Delegate)ExecuteAsync);
        target.MapPost("/api/files", (Delegate)ExecuteAsync);
        target.MapGet("/api/files/operations", (Delegate)ExecuteAsync);
        target.MapGet("/api/files/{id:guid}", (Delegate)ExecuteAsync);
        target.MapPost("/api/tasks/{id:guid}/{op}", (Delegate)ExecuteAsync);
        async Task<IResult> ExecuteAsync(HttpContext context)
        {
            arrivals++;
            var (status, api) = await OperationRoutes.MatchAsync(context.Request, deployedApis, context.RequestAborted);
            if (status != 200) return Results.StatusCode(status);
            var op = api.GetProperty("operation").GetString()!;
            if (context.Request.Path == "/api/json")
            {
                var input = await context.Request.ReadFromJsonAsync<JsonElement>(context.RequestAborted);
                Assert.Equal(op, input.GetProperty("op").GetString());
            }
            var proof = AuthenticationHeaderValue.Parse(context.Request.Headers.Authorization!).Parameter!;
            var result = await MachineAuthorization.AuthorizeAsync(authority, serviceCredential, proof, "File",
                api.GetProperty("code").GetString()!, op, "r1", context.RequestAborted);
            if (result == 200 && op == "Upload")
            {
                var block = new byte[8192];
                var read = await context.Request.Body.ReadAsync(block, context.RequestAborted);
                Assert.True(read > 0);
                uploadStarted.SetResult();
                await context.Request.Body.CopyToAsync(Stream.Null, context.RequestAborted);
            }
            if (result == 200) completed.Add(op);
            return Results.StatusCode(result);
        }
        await hosts.StartHostAsync(target);
        var config = new ConfigurationBuilder().AddConfiguration(fixture.Settings).AddConfiguration(hosts.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Site"] = "File", ["File:Home"] = "https://batch.example.org/", ["File:Api"] = "https://file.example.org/",
                ["File:MachineAuthority"] = "https://iam.example.org/", ["File:GatewayCredential"] = gatewayCredential
            }).Build();
        var app = await Nexus.WebGateway.WebGateway.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(s => s.AddSingleton<IForwarderHttpClientFactory>(new Services(fixture, target))));
        await hosts.StartHostAsync(app);
        gateway = app.GetTestClient();
        gateway.BaseAddress = new Uri(config["File:Home"]!);
        direct = target.GetTestClient();
        gateway.DefaultRequestHeaders.Authorization = direct.DefaultRequestHeaders.Authorization = new("Bearer", token);
    }

    public async Task DisposeAsync()
    {
        gateway?.Dispose();
        direct?.Dispose();
        authority?.Dispose();
        await hosts.DisposeAsync();
        await fixture.DisposeAsync();
    }

    [Fact]
    public async Task Only_move_can_reach_the_batch_path()
    {
        (await gateway.PostAsync("/api/batch/Move", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync("/api/batch/Delete", null)).StatusCode);
        Assert.Equal(1, arrivals);
        Assert.Equal(["Move"], completed);
    }

    [Fact]
    public async Task Query_requires_one_known_value_and_the_target_rejects_conflicting_operations()
    {
        gateway.DefaultRequestHeaders.Add("X-Nexus-Operation", "Delete");
        (await gateway.PostAsync("/api/query?op=Move", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync("/api/query?op=Delete", null)).StatusCode);
        foreach (var suffix in new[] { "", "?op=", "?op=Copy", "?op=Move&op=Delete", "?OP=Move&op=Move" })
            Assert.Equal(HttpStatusCode.BadRequest, (await gateway.PostAsync("/api/query" + suffix, null)).StatusCode);
        Assert.Equal(1, arrivals);
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsync("/api/query?op=Delete", null)).StatusCode);
        direct.DefaultRequestHeaders.Add("X-Nexus-Operation", "Delete");
        Assert.Equal(HttpStatusCode.Forbidden, (await direct.PostAsync("/api/query?op=Move", null)).StatusCode);

        // Both Move and Retry are granted. A mismatched deployment must still reject this forwarded request.
        var routes = JsonNode.Parse(deployedApis.GetRawText())!.AsArray();
        var move = routes.Single(api => api!["operation"]!.GetValue<string>() == "Move")!;
        var retry = routes.Single(api => api!["operation"]!.GetValue<string>() == "Retry")!;
        (move["routes"], retry["routes"]) = (retry["routes"]!.DeepClone(), move["routes"]!.DeepClone());
        deployedApis = JsonSerializer.SerializeToElement(routes);
        var before = arrivals;
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync("/api/query?op=Move", null)).StatusCode);
        Assert.Equal(before + 1, arrivals);
        Assert.Equal(["Move"], completed);
    }

    [Fact]
    public async Task Json_body_is_replayed_only_for_one_bounded_top_level_enum()
    {
        static Task<HttpResponseMessage> SendAsync(HttpClient client, string body) =>
            client.PostAsync("/api/json", new StreamContent(new MemoryStream(Encoding.UTF8.GetBytes(body)))
            {
                Headers = { ContentType = new MediaTypeHeaderValue("application/json") }
            });

        const string move = """{"op":"Move"}""";
        (await SendAsync(gateway, move.PadRight(32))).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await SendAsync(gateway, """{"op":"Delete"}""")).StatusCode);
        foreach (var body in new[]
        {
            "{}", "[]", "{", """{"item":{"op":"Move"}}""", """{"op":1}""", """{"op":"Copy"}""",
            """{"op":"Move","op":"Move"}""", """{"op":"Move","OP":"Delete"}""",
            move.PadRight(33), """{"op":"Move","item":"中文中文"}"""
        })
            Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(gateway, body)).StatusCode);
        var chunked = new { op = "Move", extra = new string('x', 64) };
        Assert.Equal(HttpStatusCode.BadRequest, (await gateway.PostAsJsonAsync("/api/json", chunked)).StatusCode);
        Assert.Equal(1, arrivals);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(direct, move.PadRight(33))).StatusCode);
        Assert.Equal(["Move"], completed);
    }

    [Fact]
    public async Task Methods_static_segments_uuid_and_task_operations_route_before_upload_finishes()
    {
        var id = Guid.NewGuid().ToString("D");
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync("/api/files")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.GetAsync("/api/files/operations")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsync($"/api/tasks/{id}/pause", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await gateway.GetAsync("/api/files/invalid")).StatusCode);
        Assert.Equal(0, arrivals);
        (await gateway.GetAsync("/api/files/" + id)).EnsureSuccessStatusCode();
        (await gateway.PostAsync($"/api/tasks/{id}/retry", null)).EnsureSuccessStatusCode();

        var pipe = new Pipe();
        using var content = new StreamContent(pipe.Reader.AsStream());
        var transfer = gateway.PostAsync("/api/files", content);
        try
        {
            await pipe.Writer.WriteAsync(new byte[16384]);
            await uploadStarted.Task.WaitAsync(TimeSpan.FromSeconds(30));
            await pipe.Writer.WriteAsync(new byte[1024 * 1024]);
        }
        finally
        {
            await pipe.Writer.CompleteAsync();
        }
        (await transfer).EnsureSuccessStatusCode();
        Assert.Equal(["Detail", "Retry", "Upload"], completed);
    }

    [Fact]
    public async Task Invalid_selector_upgrades_leave_the_previous_directory_live()
    {
        using var publisher = ManifestTests.Publisher(fixture, "release", "Example", "File");
        var upgrade = JsonNode.Parse(manifest.GetRawText())!;
        upgrade["baseRevision"] = "r1";
        upgrade["moduleVersion"] = "2.0.0";
        var selector = upgrade["apis"]![1]!["routes"]![2]!["selector"]!.AsObject();
        selector["value"] = "Move";
        Assert.Equal(HttpStatusCode.Conflict, (await publisher.PutAsJsonAsync(Publish, upgrade)).StatusCode);
        selector["value"] = "Delete";
        selector.Remove("maxBytes");
        Assert.Equal(HttpStatusCode.BadRequest, (await publisher.PutAsJsonAsync(Publish, upgrade)).StatusCode);

        (await gateway.PostAsJsonAsync("/api/json", new { op = "Move" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await gateway.PostAsJsonAsync("/api/json", new { op = "Delete" })).StatusCode);
        Assert.Equal(1, arrivals);
        Assert.Equal(["Move"], completed);
    }
}
