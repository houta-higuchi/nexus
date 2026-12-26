using Nexus.Integration.TestBase.Fixtures;
using Npgsql;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Configuration;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Microsoft.Extensions.Logging;
using Nexus.Iam.IntegrationTests.Machines;
using Xunit;

using static Nexus.Iam.IntegrationTests.Gateway.OnlineDelegationTests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class TaskDelegationTests
{
    public TaskDelegationTests()
    {
    }

    [Fact]
    public async Task Worker_restores_a_submitted_task_after_logout_and_must_prove_an_active_call_twice()
    {
        await using var site = new FileAuthorizationFixture();
        using var node = new FileJobNode(site);
        site.Identity.Settings["Authorization:FileQa:Verification:Origin"] = "https://assistant.test/";
        site.ConfigureIam = services => services.AddHttpClient("AssistantTask").ConfigurePrimaryHttpMessageHandler(() => node);
        await site.StartAsync(true, "Workbench", "Upload");
        var (file, _) = await VersionGrantTests.UploadAsync(site.Gateway);
        var (_, prior) = await VersionGrantTests.UploadAsync(site.Gateway, file, 1);
        var (_, version) = await VersionGrantTests.UploadAsync(site.Gateway, file, 2);
        await VersionGrantTests.UploadAsync(site.Gateway, file, 3);
        var admin = site.Admin;
        var iam = site.Identity;
        (await admin.PostAsJsonAsync("/api/iam/applications", new
        {
            code = "Assistant", name = "Assistant", home = "https://assistant.test/", enabled = true
        })).EnsureSuccessStatusCode();
        await PublishAsync(iam, "Assistant", "FileBridge", "file-bridge", "0", "FileQa.DelegateQa");
        await PublishAsync(iam, "Assistant", "FileJobs", "file-jobs", "r1", "FileQa.Run");
        await PublishAsync(iam, "Assistant", "FileQa", "file-qa", "r2", "FileQa.VerifyTask");
        await site.PublishCutoverAsync("2.0.0", "r1");
        await VersionGrantTests.PublishAsync(iam, "r2");
        await PublishAsync(iam, "File", "FileGrants", "file-grants", "r3",
            "File.VersionGrant.GrantService", "File.VersionGrant.RevokeService", "File.VersionGrant.Sources");
        await PublishAsync(iam, "File", "FileRead", "file-read", "r4",
            "FileRead.Check", "FileRead.Metadata", "FileRead.Content");

        const string clientId = "worker-qa";
        const string callback = "https://assistant.test/bff/callback";
        var clientSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/clients", new
        {
            clientId = "assistant-web", name = "Assistant", application = "Assistant", enabled = true,
            callback, logout = "https://assistant.test/", scope = "openid offline_access"
        }));
        var userRole = await RoleAsync("OnlineReader", "Assistant.Access");
        var workerRole = await RoleAsync("WorkerService", "File.Access");
        var features = new[] { "QaCheck", "QaMetadata", "QaContent" };
        await AllowAsync(userRole, "File", [.. features, "VersionQa"]);
        await AllowAsync(userRole, "Assistant", ["FileQa.DelegateQa", "RunFileQa"]);
        await AllowAsync(workerRole, "File", features, true);
        const string userName = "qareader";
        await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/users", new { userName, name = "读取者", password = iam.Password }));
        var actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=" + userName))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        await SuccessAsync(await admin.PutAsJsonAsync($"/api/iam/users/{actor}/roles", new { roles = new[] { "OnlineReader" } }));
        using var user = (await iam.LoginAsync(userName, iam.Password, "assistant-web", clientSecret, callback)).Api;
        var userToken = user.DefaultRequestHeaders.Authorization!.Parameter!;
        var secret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "后台问答", clientId, kind = "service", application = "Assistant", enabled = true, roleIds = new[] { workerRole }
        }));
        using var auth = site.Auth();
        var machine = await MachineIdentityTests.AccessTokenAsync(auth, clientId, secret, "File");
        var issue = Credential(iam.Settings, "issuer", "issue", "Assistant");
        var target = Credential(iam.Settings, "recipient", "target", "File");
        const string key = "Authorization:FileQa:Bindings:worker:";
        iam.Settings[key + "Source"] = "issuer";
        iam.Settings[key + "Target"] = "recipient";
        iam.Settings[key + "ClientId"] = clientId;
        iam.Settings[key + "SourceRevision"] = "r3";
        iam.Settings[key + "TargetRevision"] = "r5";
        iam.Settings[key + "Mode"] = "onBehalfTask";
        iam.Settings[key + "Purpose"] = "qa";
        iam.Settings[key + "RoleId"] = workerRole.ToString();
        iam.Settings[key + "LifetimeSeconds"] = "60";
        iam.Settings[key + "Operations:0"] = "FileRead.Check";
        iam.Settings[key + "Operations:1"] = "FileRead.Metadata";
        iam.Settings[key + "Operations:2"] = "FileRead.Content";

        var manager = await MachineIdentityTests.ReaderAsync(admin);
        await AllowAsync(manager, "File", ["Workbench", "GrantList", "GrantCreate", "GrantRevoke", "GrantCaller",
            "RevokeCaller", "GrantSources"]);
        site.Settings["File:Authorization:VersionGrantUser"] = VersionGrantTests.Credential(iam.Settings, "user");
        site.Settings["File:Authorization:FileQaSite"] = Credential(iam.Settings, "manager", "site", "File");
        site.Settings["File:Authorization:WorkerTarget"] = target;
        site.Settings["File:Authorization:WorkerClientId"] = clientId;
        site.Settings["File:Authorization:WorkerRoleId"] = workerRole.ToString();
        var actions = new[] { "GrantService", "RevokeService", "Sources" };
        for (var n = 0; n < actions.Length; n++)
            iam.Settings["Authorization:MachineExecutors:manager:Operations:" + n] = "File.VersionGrant." + actions[n];
        foreach (var group in new[] { "GrantAdministrators", "ServiceGrantAdministrators" })
        {
            var path = "File:Authorization:" + group + ":0:";
            site.Settings[path + "RoleId"] = manager.ToString();
            site.Settings[path + "Scope"] = "global";
            site.Settings[path + "FileId"] = file.ToString();
            site.Settings[path + "VersionId"] = version.ToString();
            site.Settings[path + "VersionScope"] = "fixed";
            site.Settings[path + "Principal"] = "worker";
            site.Settings[path + "Purposes:0"] = "qa";
        }
        const string verifyClient = "iam-assistant";
        var verifyRole = await RoleAsync("TaskVerification", "Assistant.Access");
        await AllowAsync(verifyRole, "Assistant", ["Assistant.FileQa.VerifyTask"], true);
        var verifySecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "回查", clientId = verifyClient, kind = "service", application = "IAM", enabled = true, roleIds = new[] { verifyRole }
        }));
        var verifyCredential = Credential(iam.Settings, "verifier", "machine", "Assistant");
        const string verifyKey = "Authorization:FileQa:Verification:";
        iam.Settings[verifyKey + "ClientId"] = verifyClient;
        iam.Settings[verifyKey + "Secret"] = verifySecret;
        iam.Settings[verifyKey + "RoleId"] = verifyRole.ToString();
        iam.Settings["Authorization:MachineExecutors:verifier:ClientId"] = verifyClient;
        iam.Settings["Authorization:MachineExecutors:verifier:Operations:0"] = "FileQa.VerifyTask";

        string TaskCredential(string name, string stage, string peer, string value)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var path = "Authorization:MachineExecutors:" + name + ":";
            iam.Settings[path + "Application"] = "Assistant";
            iam.Settings[path + "Stage"] = stage;
            iam.Settings[path + "TaskApi"] = "FileQa.Run";
            iam.Settings[path + peer] = value;
            iam.Settings[path + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            return token;
        }
        var submit = TaskCredential("qaSubmit", "service", "Worker", "qaWorker");
        var worker = TaskCredential("qaWorker", "task", "Source", "qaSubmit");
        iam.Settings[key + "Submit"] = "qaSubmit";
        iam.Settings[key + "Worker"] = "qaWorker";
        var onlineRole = await RoleAsync("OnlineService", "File.Access");
        await AllowAsync(onlineRole, "File", features, true);
        var liveSecret = await MachineIdentityTests.SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
        {
            name = "在线", clientId = "online-reader", kind = "service", application = "Assistant", enabled = true, roleIds = new[] { onlineRole }
        }));
        var onlineIssue = Credential(iam.Settings, "liveIssuer", "issue", "Assistant");
        site.Settings["File:Authorization:OnlineTarget"] = Credential(iam.Settings, "liveTarget", "target", "File");
        site.Settings["File:Authorization:OnlineClientId"] = "online-reader";
        site.Settings["File:Authorization:OnlineRoleId"] = onlineRole.ToString();
        const string online = "Authorization:FileQa:Bindings:online:";
        foreach (var suffix in new[] { "Purpose", "Operations:0", "LifetimeSeconds", "SourceRevision", "TargetRevision" })
            iam.Settings[online + suffix] = iam.Settings[key + suffix];
        iam.Settings[online + "Source"] = "liveIssuer";
        iam.Settings[online + "Target"] = "liveTarget";
        iam.Settings[online + "ClientId"] = "online-reader";
        iam.Settings[online + "Mode"] = "delegated";
        iam.Settings[online + "RoleId"] = onlineRole.ToString();
        const string service = "File:Authorization:ServiceGrantAdministrators:";
        foreach (var suffix in new[] { "RoleId", "Scope", "FileId", "VersionScope", "VersionId", "Purposes:0" })
            site.Settings[service + "1:" + suffix] = site.Settings[service + "0:" + suffix];
        site.Settings[service + "1:Principal"] = "online";
        await site.DeployAsync("r5");
        var root = $"/api/file/files/{file}";
        var prefix = root + $"/versions/{version}";
        var grants = root + "/delegate-grants";
        var userGrant = new { roleId = userRole, scope = "global", organizationId = (Guid?)null, purpose = "qa" };
        var callerGrant = new { principal = "worker", versionScope = "fixed", versionId = version, roleId = workerRole, purpose = "qa" };
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(prefix + "/grants", userGrant));
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, callerGrant));

        var liveGrant = callerGrant with { principal = "online", roleId = onlineRole };
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, liveGrant));
        Assert.False((await site.Gateway.PostAsJsonAsync(grants, callerGrant with { roleId = onlineRole })).IsSuccessStatusCode);
        if (Environment.GetEnvironmentVariable("NEXUS_NODE_FILE_ACCESS") != "1") return;
        using var log = new CapturedLogs();
        using (var scope = site.FileScope())
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>().AddProvider(log);
        using (var scope = iam.Routes().ServiceProvider.CreateScope())
            scope.ServiceProvider.GetRequiredService<ILoggerFactory>().AddProvider(log);
        await using var database = new TestEnvironment();
        await database.StartPostgreSqlAsync();
        var connection = new NpgsqlConnectionStringBuilder(database.Settings["ConnectionStrings:Default"]);
        var config = new
        {
            db = new UriBuilder("postgres", connection.Host!, connection.Port, connection.Database!)
                { UserName = connection.Username, Password = connection.Password }.Uri.AbsoluteUri,
            authority = "https://iam.example.org/", issuer = "https://issuer.test/", file = "https://api.file.example.org/",
            sourceRevision = "r3", targetRevision = "r5", submit, worker,
            issue = new { credential = issue, clientId, secret },
            online = new { credential = onlineIssue, clientId = "online-reader", secret = liveSecret },
            verifier = new { credential = verifyCredential, clientId = verifyClient }
        };
        await node.StartAsync(config);
        async Task<JsonElement> SubmitAsync(string token)
        {
            var message = await node.CommandAsync("submit", new { token, runId = Guid.NewGuid(), version = new { fileId = file, versionId = version } });
            Assert.Equal("taskId", Assert.Single(message.EnumerateObject()).Name);
            return message;
        }
        var submitted = await SubmitAsync(userToken);
        var taskId = submitted.GetProperty("taskId").GetGuid();
        using var logout = new HttpRequestMessage(HttpMethod.Post, "/auth/session?application=Assistant");
        logout.Headers.Authorization = user.DefaultRequestHeaders.Authorization;
        logout.Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" });
        await SuccessAsync(await auth.SendAsync(logout));
        await node.StartAsync(config);
        var queued = Assert.Single((await node.CommandAsync("pending", new { })).EnumerateArray());
        Assert.True(JsonElement.DeepEquals(submitted, queued));
        var started = await node.CommandAsync("run", queued);
        Assert.True(started.ValueKind == JsonValueKind.True, "Startup failed after HTTP " + string.Join(",", node.Statuses));
        Assert.Equal(2, node.Checks);
        Assert.Equal(1, node.Reads);
        var audit = (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!;
        Assert.Equal(2, audit.Count(e => e.GetProperty("action").GetString() == "TaskAllowed" &&
            e.GetProperty("target").GetString() == taskId.ToString()));
        var read = Assert.Single(log.Records, fields =>
            fields.Any(x => x.Key == "CallId" && Equals(x.Value, node.Calls.Single())) &&
            fields.Any(x => x.Key == "VersionId" && Equals(x.Value, version)) &&
            fields.Any(x => x.Key == "GrantIds" && !string.IsNullOrEmpty(x.Value?.ToString())));
        var chain = read.Single(field => field.Key == "ChainId").Value!.ToString();
        var hops = audit.Where(e => e.GetProperty("action").GetString() == "DelegatedCallAllowed")
            .Select(e => JsonSerializer.Deserialize<JsonElement>(e.GetProperty("after").GetString()!))
            .Where(e => e.GetProperty("chainId").GetString() == chain).ToArray();
        Assert.Equal(2, hops.Select(h => h.GetProperty("decisionId").GetString()).Distinct().Count());
        Assert.All(hops, hop => Assert.Equal("FileQa.Run", hop.GetProperty("sourceApi").GetString()));
        var recorded = JsonSerializer.Serialize(audit) + string.Join("\n", log.Messages);
        foreach (var sensitive in new[] { node.Relation!, userToken, machine, secret, "manual 2", verifySecret })
            Assert.False(recorded.Contains(sensitive, StringComparison.Ordinal));
        async Task<JsonElement> ResultAsync(string token) => await node.CommandAsync("result", new { taskId, token });
        Assert.Equal(JsonValueKind.Null, (await ResultAsync(userToken)).ValueKind);
        using var returned = (await iam.LoginAsync(userName, iam.Password, "assistant-web", clientSecret, callback)).Api;
        var current = returned.DefaultRequestHeaders.Authorization!.Parameter!;
        Assert.Equal("processed V3", (await ResultAsync(current)).GetProperty("results")[0].GetString());

        var retry = await SubmitAsync(current);
        var id = retry.GetProperty("taskId").GetGuid();
        var relation = node.Relation!;
        async Task<bool> RunAsync() => (await node.CommandAsync("run", retry)).GetBoolean();

        // An identifier, a bare relation and a user token are never File delegation proofs.
        using var direct = site.Anonymous();
        direct.BaseAddress = new Uri("https://api.file.example.org/");
        var location = $"/internal/file/files/{file}/versions/{version}/qa/content?requireCurrent=false";
        async Task RejectAsync(Guid task, Guid callId, string bearer, string proof, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new("Bearer", bearer);
            request.Headers.Add("X-Nexus-Call-Id", callId.ToString());
            request.Headers.Add("X-Nexus-Task-Id", task.ToString());
            request.Headers.Add("X-Nexus-Upstream-Proof", proof);
            using var rejected = await direct.SendAsync(request);
            Assert.False(rejected.IsSuccessStatusCode);
            Assert.DoesNotContain("manual", await rejected.Content.ReadAsStringAsync());
        }
        foreach (var invalid in new[] { id.ToString(), relation, actor.ToString(), current })
            await RejectAsync(id, Guid.NewGuid(), machine, invalid, location);
        node.BeforeIssue = request =>
        {
            request.Headers.Remove("X-Nexus-Upstream-Proof");
            request.Headers.Add("X-Nexus-Upstream-Proof", actor.ToString());
        };
        Assert.False(await RunAsync());
        node.BeforeIssue = null;
        Assert.Equal(1, node.Reads);

        foreach (var change in new Action<JsonNode>[]
        {
            body => body["actorId"] = Guid.NewGuid(),
            body => body["clientId"] = "online-reader",
            body => body["target"]!["application"] = "Assistant",
            body => body["call"]!["purpose"] = "download",
            body => body["call"]!["versionId"] = prior
        })
        {
            node.ChangeVerification = change;
            Assert.False(await RunAsync());
        }
        node.ChangeVerification = null;
        node.BeforeVerify = request =>
        {
            request.Headers.Authorization = new("Bearer", machine);
        };
        Assert.Equal("unavailable", (await node.CommandAsync("run", retry)).GetString());
        node.BeforeVerify = null;
        Assert.Equal(1, node.Reads);

        node.BeforeRead = async request =>
        {
            var bearer = request.Headers.Authorization!.Parameter!;
            var proof = request.Headers.GetValues("X-Nexus-Upstream-Proof").Single();
            var callId = node.Calls.Last();
            await RejectAsync(taskId, callId, bearer, proof, location);
            await RejectAsync(id, Guid.NewGuid(), bearer, proof, location);
            await RejectAsync(id, callId, bearer, proof, location.Replace(file.ToString(), Guid.NewGuid().ToString()));
            await RejectAsync(id, callId, bearer, proof, location.Replace(version.ToString(), prior.ToString()));
            await RejectAsync(id, callId, bearer, proof, location.Replace("content", "metadata"));
            await RejectAsync(id, callId, bearer, proof, location.Replace("/qa/", "/index/"));
            await RejectAsync(id, callId, current, proof, location);
            await AllowAsync(userRole, "File", ["QaCheck", "VersionQa"]);
        };
        Assert.False(await RunAsync());
        await AllowAsync(userRole, "File", [.. features, "VersionQa"]);
        iam.Settings[key + "LifetimeSeconds"] = "2";
        node.BeforeRead = _ => Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(await RunAsync());
        iam.Settings[key + "LifetimeSeconds"] = "60";
        node.BeforeRead = null;
        var sources = await site.Gateway.GetFromJsonAsync<JsonElement>(prefix + "/grant-sources");
        var workerGrant = Assert.Single(sources.GetProperty("items").EnumerateArray(),
            row => row.GetProperty("principal").GetString() == "worker").GetProperty("grantId").GetGuid();
        await SuccessAsync(await site.Gateway.DeleteAsync(grants + "/" + workerGrant));
        Assert.False(await RunAsync());
        await SuccessAsync(await site.Gateway.PostAsJsonAsync(grants, callerGrant));
        string? used = null, token = null;
        node.BeforeRead = request =>
        {
            used = request.Headers.GetValues("X-Nexus-Upstream-Proof").Single();
            token = request.Headers.Authorization!.Parameter!;
            return Task.CompletedTask;
        };
        Assert.True(await RunAsync());
        await RejectAsync(id, node.Calls.Last(), token!, used!, location);
        Assert.Equal(node.Calls.Count, node.Calls.Distinct().Count());
        var cancelled = await SubmitAsync(current);
        node.BeforeRead = async _ =>
        {
            var result = await node.CommandAsync("cancel", new { actor, taskId = cancelled.GetProperty("taskId") });
            Assert.True(result.GetBoolean());
        };
        Assert.False((await node.CommandAsync("run", cancelled)).GetBoolean());
        var reads = node.Reads;
        node.BeforeRead = null;
        Assert.False((await node.CommandAsync("run", cancelled)).GetBoolean());
        var revoked = await SubmitAsync(current);
        await AllowAsync(userRole, "Assistant", ["FileQa.DelegateQa"]);
        Assert.False((await node.CommandAsync("run", revoked)).GetBoolean());
        await AllowAsync(userRole, "Assistant", ["FileQa.DelegateQa", "RunFileQa"]);
        await AllowAsync(userRole, "File", ["VersionQa"]);
        Assert.Equal(JsonValueKind.Null, (await ResultAsync(current)).ValueKind);
        await AllowAsync(userRole, "File", [.. features, "VersionQa"]);
        await SuccessAsync(await admin.PutAsJsonAsync($"/api/iam/users/{actor}/active", new { isActive = false }));
        Assert.False((await node.CommandAsync("run", revoked)).GetBoolean());
        Assert.Equal(reads, node.Reads);

        async Task<Guid> RoleAsync(string name, string permission)
        {
            await SuccessAsync(await admin.PostAsJsonAsync("/api/iam/roles", new { name, permissions = new[] { permission } }));
            return (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/roles"))!
                .Single(r => r.GetProperty("name").GetString() == name).GetProperty("id").GetGuid();
        }

        async Task AllowAsync(Guid role, string application, string[] enabled, bool service = false)
        {
            var path = $"/api/iam/roles/{role}/features/{application}";
            var data = await admin.GetFromJsonAsync<JsonElement>(path);
            var scopes = data.GetProperty("contributions").EnumerateObject().Where(x => enabled.Contains(x.Value.GetString()))
                .ToDictionary(x => x.Name, _ => "all");
            var reads = data.GetProperty("readOptions").EnumerateObject()
                .Where(x => scopes.Keys.Any(k => x.Name.StartsWith(k + "/", StringComparison.Ordinal)))
                .ToDictionary(x => x.Name, _ => "plain");
            var writes = data.GetProperty("writeOptions").EnumerateArray().Select(x => x.GetString()!)
                .Where(x => scopes.Keys.Any(k => x.StartsWith(k + "/", StringComparison.Ordinal))).ToArray();
            await SuccessAsync(await admin.PutAsJsonAsync(path, new
            {
                revision = data.GetProperty("revision"), features = enabled, scopes, reads, writes,
                machineSubjects = service ? new[] { "service" } : Array.Empty<string>()
            }));
        }
    }

}
