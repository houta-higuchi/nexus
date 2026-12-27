using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Nexus.Integration.TestBase.Fixtures;
using Yarp.ReverseProxy.Forwarder;
using GatewayHost = Nexus.WebGateway.WebGateway;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Machines;
using static Nexus.Iam.IntegrationTests.Gateway.OnlineDelegationTests;
using System.Net.Http.Json;
using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class AssistantScopeTests
{
    public AssistantScopeTests()
    {
    }

    [Fact]
    public async Task Independent_publishers_register_closed_attachments_and_statistics_on_the_current_baselineAsync()
    {
        await using var iam = new AdminFixture();
        await iam.StartAsync();
        using var admin = (await iam.LoginAsync()).Api;
        await iam.GrantAsync("IAM.Applications", "IAM.Roles", "IAM.Audit");
        foreach (var app in new[] { "Assistant", "File" })
        {
            if (app == "Assistant")
                (await admin.PostAsJsonAsync("/api/iam/applications", new
                {
                    code = app, name = app, home = "https://assistant.test/", enabled = true
                })).EnsureSuccessStatusCode();
            var prefix = app == "File" ? "File" : "";
            var file = app == "File" ? "file-" : "";
            await OnlineDelegationTests.PublishAsync(iam, app, prefix + "Attachment", file + "attachment", "0");
            await OnlineDelegationTests.PublishAsync(iam, app, prefix + "Statistics", file + "statistics", "r1");
        }
    }

    [Theory]
    [InlineData("Attachment", "private-attachments", "Upload", "Create", "privateAttachmentAssignment")]
    [InlineData("Statistics", "statistics", "Temperature", "Freeze", "statisticsAssignment")]
    [InlineData("Attachment", "private-attachments", "Run", "Content", "privateAttachmentAssignment")]
    public async Task Delegation_binds_the_actual_call_and_rechecks_user_and_serviceAsync(
        string group, string path, string operation, string targetApi, string capability)
    {
        await using var iam = new AdminFixture();
        var task = operation == "Run";
        using var lease = new TaskLease();
        if (task) iam.Settings["Authorization:Attachment:Verification:Origin"] = "https://assistant.test/";
        await iam.StartAsync(configureApi: services => services.AddHttpClient("AttachmentTask")
            .ConfigurePrimaryHttpMessageHandler(() => lease));
        using var admin = (await iam.LoginAsync("admin", iam.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        var apiCode = group + "." + operation;
        var targetCode = "File" + group + "." + targetApi;
        var template = group.ToLowerInvariant();
        await PublishAsync(iam, "Assistant", group, template, "0", task
            ? [apiCode, "Attachment.Parse", "Attachment.VerifyTask"] : [apiCode]);
        using var publisher = Manifests.ManifestTests.Publisher(iam, "cutover", "FileCutover", "File");
        await SuccessAsync(await publisher.PutAsJsonAsync("/authorization/v1/applications/File/modules/FileCutover/manifest", new
        {
            schemaVersion = "1.0", moduleVersion = "2.0.0", baseRevision = "0",
            resources = Array.Empty<object>(), features = Array.Empty<object>(), apis = Array.Empty<object>()
        }));
        var expire = "File" + group + ".Expire";
        await PublishAsync(iam, "File", "File" + group, "file-" + template, "r1", targetCode, expire);

        const string clientId = "scope-online";
        const string callback = "https://assistant.test/bff/callback";
        var clientSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/clients", new
        {
            clientId = "assistant-web", name = "Assistant", application = "Assistant", enabled = true,
            callback, logout = "https://assistant.test/", scope = "openid offline_access"
        }));
        var userRole = await RoleAsync("OnlineReader", "Assistant.Access");
        var onlineRole = await RoleAsync("OnlineService", "File.Access");
        await AllowAsync(userRole, "File", [targetCode]);
        await AllowAsync(userRole, "Assistant", task ? [apiCode, "Attachment.Parse"] : [apiCode]);
        await AllowAsync(onlineRole, "File", [targetCode], true);
        const string userName = "qareader";
        await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = "读取者", password = iam.Password }));
        var actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        await SuccessAsync(await admin.PutAsJsonAsync($"/api/iam/users/{actor}/roles", new { roles = new[] { "OnlineReader" } }));
        using var user = (await iam.LoginAsync(userName, iam.Password, "assistant-web", clientSecret, callback)).Api;
        var userToken = user.DefaultRequestHeaders.Authorization!.Parameter!;
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "在线处理器", clientId, kind = "service", application = "Assistant", enabled = true, roleIds = new[] { onlineRole }
        }));
        using var auth = iam.Auth();
        var machine = await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "File");
        var issue = Executor(iam.Settings, "issuer", "issue", "Assistant");
        var target = Executor(iam.Settings, "recipient", "target", "File");
        var gateway = Executor(iam.Settings, "gatewayAi", "gateway", "Assistant");
        var server = Executor(iam.Settings, "site", "site", "Assistant");
        iam.Settings["Authorization:MachineExecutors:site:Operations:0"] = apiCode;
        var key = $"Authorization:{group}:Bindings:{(task ? "worker" : "online")}:";
        iam.Settings[key + "Source"] = "issuer";
        iam.Settings[key + "Target"] = "recipient";
        iam.Settings[key + "ClientId"] = clientId;
        iam.Settings[key + "SourceRevision"] = "r1";
        iam.Settings[key + "TargetRevision"] = "r2";
        iam.Settings[key + "Mode"] = task ? "onBehalfTask" : "delegated";
        iam.Settings[key + "RoleId"] = onlineRole.ToString();
        iam.Settings[key + "LifetimeSeconds"] = "60";
        iam.Settings[key + "Operations:0"] = targetCode;
        using var api = iam.Api();
        var source = new { application = "Assistant", api = apiCode, operation = apiCode, revision = "r1" };
        var entry = new { application = "File", api = targetCode, operation = targetCode, revision = "r2" };
        var envelope = new { schemaVersion = "1.0", mode = "user", stage = "service", entry = source, capabilities = new[] { capability } };
        var precheck = new { schemaVersion = "1.0", mode = "user", stage = "gateway", source.application, source.api,
            source.operation, source.revision, capabilities = Array.Empty<string>() };
        if (task)
        {
            await WorkerAsync();
            return;
        }
        await SuccessAsync(await PostAsync(gateway, userToken, null, precheck));
        await SuccessAsync(await PostAsync(server, userToken, null, envelope));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostAsync(server, userToken, null,
            envelope with { capabilities = new[] { "fileQaAssignment" } })).StatusCode);
        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await PostAsync(server, userToken, null,
            envelope with { entry = source with { revision = "stale" } })).StatusCode);
        var id = Guid.NewGuid();
        object Call(Guid callId, bool changed = false) => group == "Attachment"
            ? new { callId, purpose = "upload", requestId = id, fileName = "sample.txt", length = changed ? 2 : 1, sha256 = new string('a', 64) }
            : new { callId, purpose = "statistics", requestId = id, scopeId = "controlled", sourceRevision = changed ? "v2" : "v1",
                directoryIds = new[] { id, actor }, ruleId = "synthetic-temperature-v1" };
        object Issue(object call) => new { schemaVersion = "1.0", mode = "delegated", source, target = entry, call };
        object Check(object call) => new { schemaVersion = "1.0", mode = "delegated", stage = "service", entry, call, capabilities = new[] { capability } };
        async Task<string> ProofAsync(Guid callId)
        {
            var issued = await PostAsync(issue, machine, userToken, Issue(Call(callId)));
            await SuccessAsync(issued);
            var receipt = await issued.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal(callId, receipt.GetProperty("callId").GetGuid());
            return Assert.Single(issued.Headers.GetValues("X-Nexus-Delegation-Proof"));
        }

        var first = Guid.NewGuid();
        var proof = await ProofAsync(first);
        var accepted = await PostAsync(target, machine, proof, Check(Call(first)));
        await SuccessAsync(accepted);
        var result = await accepted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(actor, result.GetProperty("subject").GetProperty("subjectId").GetGuid());
        Assert.Equal(clientId, result.GetProperty("service").GetProperty("clientId").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(target, machine, proof, Check(Call(first)))).StatusCode);
        // Management views expose the chain, not the business call or version IDs.
        var chainId = result.GetProperty("chainId").GetString();
        var events = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var hops = events!.Where(row => row.GetProperty("action").GetString() == "DelegatedCallAllowed")
            .Select(row => JsonSerializer.Deserialize<JsonElement>(row.GetProperty("after").GetString()!))
            .Where(row => row.GetProperty("chainId").GetString() == chainId).ToArray();
        Assert.Equal(2, hops.Select(row => row.GetProperty("decisionId").GetString()).Distinct().Count());
        Assert.All(hops, hop => Assert.Equal(targetCode, hop.GetProperty("operation").GetString()));
        Assert.Contains(events!, row => row.GetProperty("action").GetString() == "DelegatedCallDenied" &&
            JsonSerializer.Deserialize<JsonElement>(row.GetProperty("after").GetString()!).GetProperty("chainId").GetString() == chainId);
        var audit = JsonSerializer.Serialize(events);
        foreach (var sensitive in new[] { userToken, machine, proof, "sample.txt" })
            Assert.DoesNotContain(sensitive, audit);
        var second = Guid.NewGuid();
        proof = await ProofAsync(second);
        Assert.Equal(HttpStatusCode.Unauthorized, (await PostAsync(target, machine, proof, Check(Call(second, true)))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(issue, machine, userToken, Issue(new { callId = second, purpose = "qa", actor }))).StatusCode);
        foreach (var role in new[] { userRole, onlineRole })
        {
            var pending = Guid.NewGuid();
            proof = await ProofAsync(pending);
            await AllowAsync(role, "File", [targetCode], role == onlineRole, omitPermission: true);
            Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(target, machine, proof, Check(Call(pending)))).StatusCode);
            await AllowAsync(role, "File", [targetCode], role == onlineRole);
        }
        if (apiCode == "Attachment.Upload")
            await CheckUploadProfileAsync(iam, gateway, clientSecret, userName, () => AllowAsync(userRole, "Assistant", []));
        else await AllowAsync(userRole, "Assistant", []);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(gateway, userToken, null, precheck)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(server, userToken, null, envelope)).StatusCode);

        // A cleanup identity has exactly one role for its own application and task.
        const string cleanup = "cleanup";
        var dedicated = await RoleAsync("Expiry", "File.Access");
        await AllowAsync(dedicated, "File", [expire], true);
        var cleanupSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "清理", clientId = cleanup, kind = "service", application = "File", enabled = true, roleIds = new[] { dedicated }
        }));
        var cleaner = await MachineIdentityTests.AccessTokenAsync(auth, cleanup, cleanupSecret, "File");
        var cleanupCredential = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        const string prefix = "Authorization:MachineExecutors:expire:";
        iam.Settings[prefix + "Application"] = "File";
        iam.Settings[prefix + "Stage"] = "task";
        iam.Settings[prefix + "TaskApi"] = expire;
        iam.Settings[prefix + "ClientId"] = cleanup;
        iam.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(cleanupCredential)));
        var admission = precheck with
        {
            application = "File", stage = "task", mode = "machine", api = expire, operation = expire, revision = entry.revision
        };
        await SuccessAsync(await PostAsync(cleanupCredential, cleaner, null, admission, Guid.NewGuid()));
        await AllowAsync(dedicated, "File", [expire, targetCode], true);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await PostAsync(cleanupCredential, cleaner, null, admission, Guid.NewGuid())).StatusCode);

        async Task WorkerAsync()
        {
            var taskId = Guid.NewGuid();
            var submit = Admission("submit", "service", "Worker", "worker");
            var worker = Admission("worker", "task", "Source", "submit");
            iam.Settings[key + "Submit"] = "submit";
            iam.Settings[key + "Worker"] = "worker";
            const string executors = "Authorization:MachineExecutors:";
            var taskData = Executor(iam.Settings, "data", "taskData", "Assistant");
            iam.Settings[executors + "data:Admission"] = apiCode;
            iam.Settings[executors + "data:Stage"] = "task";
            iam.Settings[executors + "data:Worker"] = "worker";
            iam.Settings[executors + "data:Operations:0"] = "Attachment.Parse";
            const string verifierId = "iam-private";
            const string verify = "Attachment.VerifyTask";
            var role = await RoleAsync("TaskVerification", "Assistant.Access");
            await AllowAsync(role, "Assistant", [verify], true);
            var verifierSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
            {
                name = "回查", clientId = verifierId, kind = "service", application = "IAM", enabled = true, roleIds = new[] { role }
            }));
            var verifyCredential = Executor(iam.Settings, "verifier", "machine", "Assistant");
            const string verification = "Authorization:Attachment:Verification:";
            iam.Settings[verification + "ClientId"] = verifierId;
            iam.Settings[verification + "Secret"] = verifierSecret;
            iam.Settings[verification + "RoleId"] = role.ToString();
            iam.Settings[executors + "verifier:ClientId"] = verifierId;
            iam.Settings[executors + "verifier:Operations:0"] = verify;
            var ticket = await PostAsync(submit, userToken, null, precheck with { stage = "service" }, taskId);
            await SuccessAsync(ticket);
            var relation = Assert.Single(ticket.Headers.GetValues("X-Nexus-Task-Proof"));
            const string mode = "onBehalfTask";
            await SuccessAsync(await PostAsync(worker, relation, null, precheck with { stage = "task", mode = mode }, taskId));
            var parse = new
            {
                schemaVersion = "1.0", mode, stage = "task", taskId,
                entry = source with { api = "Attachment.Parse", operation = "Attachment.Parse" }, envelope.capabilities
            };
            await SuccessAsync(await PostAsync(taskData, relation, null, parse));
            var call = new { taskId, callId = Guid.NewGuid(), purpose = "qa", fileId = Guid.NewGuid(), versionId = Guid.NewGuid() };
            var pending = await PostAsync(issue, machine, relation, new { schemaVersion = "1.0", mode, source, target = entry, call });
            await SuccessAsync(pending);
            var delegated = Assert.Single(pending.Headers.GetValues("X-Nexus-Delegation-Proof"));
            Assert.Equal(1, lease.Count);
            Assert.Equal(actor, lease.Payload.GetProperty("actorId").GetGuid());
            Assert.Equal(clientId, lease.Payload.GetProperty("clientId").GetString());
            Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(call), lease.Payload.GetProperty("call")));
            await SuccessAsync(await PostAsync(verifyCredential, lease.Token!, null, envelope with
            {
                mode = "machine", entry = source with { api = verify, operation = verify }
            }));
            lease.Cancelled = true;
            var refused = await PostAsync(target, machine, delegated,
                new { schemaVersion = "1.0", mode, stage = "service", entry, call, envelope.capabilities });
            Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
            Assert.Equal(2, lease.Count);
            await AllowAsync(userRole, "Assistant", ["Attachment.Parse"]);
            Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(taskData, relation, null, parse)).StatusCode);

            string Admission(string name, string stage, string peer, string value)
            {
                var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
                var prefix = executors + name + ":";
                iam.Settings[prefix + "Application"] = "Assistant";
                iam.Settings[prefix + "Stage"] = stage;
                iam.Settings[prefix + "TaskApi"] = apiCode;
                iam.Settings[prefix + peer] = value;
                iam.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
                return token;
            }
        }

        async Task<HttpResponseMessage> PostAsync(string credential, string subject, string? upstream, object body, Guid? taskId = null)
        {
            var endpoint = credential == gateway || taskId.HasValue ? "decisions" : path + (credential == issue ? "-delegations" : "-decisions");
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://iam.example.org/authorization/v1/" + endpoint);
            request.Headers.Authorization = new("Bearer", credential);
            request.Headers.Add("X-Nexus-Subject-Proof", subject);
            if (upstream != null) request.Headers.Add("X-Nexus-Upstream-Proof", upstream);
            if (taskId.HasValue) request.Headers.Add("X-Nexus-Task-Id", taskId.Value.ToString("D"));
            request.Content = JsonContent.Create(body);
            return await api.SendAsync(request);
        }

        string Executor(IConfiguration config, string name, string profile, string application)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var prefix = $"Authorization:MachineExecutors:{name}:";
            config[prefix + "Application"] = application;
            config[prefix + "Stage"] = profile == "gateway" ? profile : "service";
            if (profile == "gateway") config[prefix + "UserHttp"] = "true";
            else config[prefix + group + "Profile"] = profile;
            config[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            return token;
        }

        async Task<Guid> RoleAsync(string name, string permission)
        {
            await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/roles", new { name, permissions = new[] { permission } }));
            return (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
                .Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        }

        async Task AllowAsync(Guid role, string application, string[] enabled, bool service = false, bool omitPermission = false)
        {
            var path = $"/api/iam/roles/{role}/features/{application}";
            var data = await admin.GetFromJsonAsync<JsonElement>(path);
            var scopes = data.GetProperty("contributions").EnumerateObject().Where(x => enabled.Contains(x.Value.GetString()))
                .ToDictionary(x => x.Name, _ => !service && application == "Assistant" ? "self" : "all");
            var reads = data.GetProperty("readOptions").EnumerateObject()
                .Where(x => scopes.Keys.Any(k => x.Name.StartsWith(k + "/", StringComparison.Ordinal)))
                .ToDictionary(x => x.Name, _ => "plain");
            var writes = data.GetProperty("writeOptions").EnumerateArray().Select(x => x.GetString()!)
                .Where(x => scopes.Keys.Any(k => x.StartsWith(k + "/", StringComparison.Ordinal))).ToArray();
            var queries = data.GetProperty("queryOptions").EnumerateArray().Select(x => x.GetString()!)
                .Where(x => scopes.Keys.Any(k => x.StartsWith(k + "/", StringComparison.Ordinal))).ToArray();
            if (!task && application == "File" && enabled.Contains(targetCode))
            {
                if (group == "Attachment") Assert.Contains(writes, k => k.EndsWith("/content", StringComparison.Ordinal));
                else Assert.Contains(queries, k => k.EndsWith("/total/aggregate", StringComparison.Ordinal));
            }
            if (omitPermission)
            {
                writes = writes.Where(k => !k.EndsWith("/content", StringComparison.Ordinal)).ToArray();
                queries = queries.Where(k => !k.EndsWith("/total/aggregate", StringComparison.Ordinal)).ToArray();
            }
            await SuccessAsync(await admin.PutAsJsonAsync(path, new
            {
                revision = data.GetProperty("revision"), features = enabled, scopes, reads, writes, queries,
                machineSubjects = service ? new[] { "service" } : Array.Empty<string>()
            }));
        }
    }

    private static async Task CheckUploadProfileAsync(AdminFixture iam, string credential, string secret,
        string userName, Func<Task> revoke)
    {
        using var auth = iam.Auth();
        await iam.LoginSessionAsync(auth, userName, iam.Password, "assistant-web", "https://assistant.test/bff/callback");
        await using var host = new TestEnvironment();
        await host.StartRedisAsync();
        var config = new ConfigurationBuilder().AddConfiguration(iam.Settings).AddConfiguration(host.Settings)
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Site"] = "Assistant", ["Assistant:Home"] = "https://assistant.test/",
                ["Assistant:ClientId"] = "assistant-web", ["Assistant:Secret"] = secret,
                ["Assistant:Api"] = "https://service.test/", ["Assistant:GatewayCredential"] = credential,
                ["Assistant:Authorization:Authority"] = "https://api.example.org/", ["Assistant:Authorization:Revision"] = "r1"
            }).Build();
        var target = new GatewayAuthorizationTests.Target(iam);
        var app = await GatewayHost.CreateAsync(["--environment=Testing"], config, web =>
            web.UseTestServer().ConfigureServices(services =>
            {
                services.ConfigureAll<OpenIdConnectOptions>(options => options.BackchannelHttpHandler = iam.IssuerHandler());
                services.AddSingleton<IForwarderHttpClientFactory>(target);
            }));
        await host.StartHostAsync(app);
        using var browser = app.GetTestClient();
        browser.BaseAddress = new Uri(config["Assistant:Home"]!);
        browser.DefaultRequestHeaders.Add("Cookie", await GatewayLogin.SignInAsync(browser, auth, "assistant-web"));
        browser.DefaultRequestHeaders.Add("X-Nexus-Permissions", "Attachment.Upload");

        async Task<bool> CanUploadAsync() =>
            (await browser.GetFromJsonAsync<JsonElement>("/bff/user")).GetProperty("permissions")
                .EnumerateArray().Any(p => p.GetString() == "Attachment.Upload");

        Assert.False(await CanUploadAsync());
        config["Assistant:Authorization:PrivateAttachments"] = "true";
        Assert.True(await CanUploadAsync());
        target.FailDecision = true;
        Assert.False(await CanUploadAsync());
        target.FailDecision = false;
        await revoke();
        Assert.False(await CanUploadAsync());
        Assert.Equal(0, target.BusinessRequests);
    }

    private sealed class TaskLease : HttpMessageHandler
    {
        public JsonElement Payload;
        public int Count;
        public bool Cancelled;
        public string? Token;

        public TaskLease()
        {
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Payload = await request.Content!.ReadFromJsonAsync<JsonElement>(cancellationToken);
            var id = Payload.GetProperty("call").GetProperty("taskId").GetGuid();
            Assert.Equal($"https://assistant.test/internal/ai/private-attachment-tasks/{id:D}/verify", request.RequestUri!.AbsoluteUri);
            Token = request.Headers.Authorization!.Parameter;
            Count++;
            return new HttpResponseMessage(Cancelled ? HttpStatusCode.NotFound : HttpStatusCode.NoContent);
        }
    }
}
