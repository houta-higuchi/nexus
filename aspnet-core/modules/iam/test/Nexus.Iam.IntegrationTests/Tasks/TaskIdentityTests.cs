using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application.Authorization;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Manifests;
using static Nexus.Iam.IntegrationTests.Machines.MachineIdentityTests;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Tasks;

public sealed class TaskIdentityTests
{
    public TaskIdentityTests()
    {
    }

    [NodeFileAccessFact]
    public async Task Node_checks_the_protected_task_relation_on_dispatch_and_after_revocationAsync()
    {
        await using var fixture = new AdminFixture();
        var source = Executor(fixture, "submit", "service");
        var worker = Executor(fixture, "worker", "task");
        using var admin = await StartAsync(fixture);
        using var user = (await fixture.LoginAsync()).Api;
        using var iam = Authority(fixture);
        var actor = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var taskId = Guid.NewGuid();
        var config = new { credential = source, application = "IAM", api = "Jobs.Run", operation = "Jobs.Generate", revision = "r1" };
        Task<JsonElement> SubmitAsync(HttpStatusCode status) => NodeFileAccess.CallAsync(iam, "taskSubmitter", config,
            new { taskId, userToken = user.DefaultRequestHeaders.Authorization!.Parameter }, status);

        var task = await SubmitAsync(HttpStatusCode.OK);
        Assert.Equal(actor, task.GetProperty("actor").GetGuid());
        Assert.Equal(taskId, task.GetProperty("taskId").GetGuid());
        var proof = task.GetProperty("proof").GetString();
        Assert.False(string.IsNullOrEmpty(proof));
        Task<JsonElement> ExecuteAsync(object record, HttpStatusCode status) =>
            NodeFileAccess.CallAsync(iam, "taskExecutor", config with { credential = worker }, record, status);

        var current = await ExecuteAsync(task, HttpStatusCode.OK);
        Assert.Equal(actor, current.GetProperty("actor").GetGuid());
        Assert.Equal(taskId, current.GetProperty("taskId").GetGuid());
        Assert.False(current.TryGetProperty("proof", out _));
        var wrongTask = new { actor, taskId = Guid.NewGuid(), proof };
        var bareId = new { actor, taskId, proof = actor };
        Assert.Equal(JsonValueKind.Null, (await ExecuteAsync(wrongTask, HttpStatusCode.Unauthorized)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ExecuteAsync(bareId, HttpStatusCode.Unauthorized)).ValueKind);
        var wrongActor = new { actor = Guid.NewGuid(), taskId, proof };
        Assert.Equal("unavailable", (await ExecuteAsync(wrongActor, HttpStatusCode.OK)).GetString());

        async Task<JsonElement[]> AuditAsync() =>
            (await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit"))!
                .Where(row => row.GetProperty("target").GetString() == taskId.ToString("D")).ToArray();

        var initial = await AuditAsync();
        await PermitAsync(admin, await ReaderAsync(admin), "IAM");
        Assert.Equal(JsonValueKind.Null, (await ExecuteAsync(task, HttpStatusCode.Forbidden)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await ExecuteAsync(task, HttpStatusCode.Forbidden)).ValueKind);
        Assert.Equal(JsonValueKind.Null, (await SubmitAsync(HttpStatusCode.Forbidden)).ValueKind);
        var denials = (await AuditAsync()).Where(row => !initial.Any(prior =>
            prior.GetProperty("id").GetGuid() == row.GetProperty("id").GetGuid())).ToArray();
        Assert.Equal(3, denials.Length);
        Assert.All(denials, row =>
        {
            Assert.Equal("TaskDenied", row.GetProperty("action").GetString());
            Assert.Equal("拒绝", row.GetProperty("result").GetString());
        });
        // IAM 根据受保护的发起关系准入。伪造 actor 的响应在 Node 端另行拒绝。
        Assert.Equal(3, initial.Length);
        Assert.All(initial, row =>
        {
            Assert.Equal("TaskAllowed", row.GetProperty("action").GetString());
            Assert.Equal("成功", row.GetProperty("result").GetString());
        });
    }

    [Fact]
    public async Task A_user_id_cannot_start_a_task_and_a_queued_task_loses_access_before_dispatch()
    {
        await using var fixture = new AdminFixture();
        var source = Executor(fixture, "submit", "service");
        var worker = Executor(fixture, "worker", "task");
        using var admin = await StartAsync(fixture);
        using var reader = (await fixture.LoginAsync()).Api;
        using var iam = Authority(fixture);
        var submit = UserTasks(iam, source);
        var run = UserTasks(iam, worker);
        var id = Guid.NewGuid();
        var queue = new Queue<Guid>();
        var tasks = new Dictionary<Guid, string>
        {
            [id] = await submit.SubmitAsync(id, reader.DefaultRequestHeaders.Authorization!.Parameter!, default)
        };
        queue.Enqueue(id);
        var user = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var writes = new List<Guid>();
        Task ExecuteAsync()
        {
            writes.Add(run.Current!.Actor);
            return Task.CompletedTask;
        }

        await DeniedAsync(HttpStatusCode.Unauthorized, () => run.RunUserAsync(id, user.ToString(), ExecuteAsync, default));
        await DeniedAsync(HttpStatusCode.Unauthorized, () => run.RunUserAsync(Guid.NewGuid(), tasks[id], ExecuteAsync, default));
        await PermitAsync(admin, await ReaderAsync(admin), "IAM");
        var next = queue.Dequeue();
        await DeniedAsync(HttpStatusCode.Forbidden, () => run.RunUserAsync(next, tasks[next], ExecuteAsync, default));
        Assert.Empty(writes);
        Assert.Null(run.Current);
    }

    [Fact]
    public async Task A_replica_runs_all_batches_but_retries_restarts_and_independent_requests_see_revocation()
    {
        await using var fixture = new AdminFixture();
        var source = Executor(fixture, "submit", "service");
        var worker = Executor(fixture, "worker", "task");
        var keys = new EphemeralDataProtectionProvider();
        using var admin = await StartAsync(fixture, keys);
        using var reader = (await fixture.LoginAsync()).Api;
        using var iam = Authority(fixture);
        var submit = UserTasks(iam, source);
        var token = reader.DefaultRequestHeaders.Authorization!.Parameter!;
        var id = Guid.NewGuid();
        var proof = await submit.SubmitAsync(id, token, default);
        var initial = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        var accepted = Assert.Single(initial!, row => row.GetProperty("target").GetString() == id.ToString("D"));
        Assert.Equal("TaskAllowed", accepted.GetProperty("action").GetString());
        Assert.Equal("成功", accepted.GetProperty("result").GetString());
        var user = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/users?userName=reader"))
            .GetProperty("items")[0].GetProperty("id").GetGuid();
        var writes = new List<string>();
        using var replica = await fixture.ReplicaAsync(iam, services => services.AddSingleton(keys));
        replica.BaseAddress = iam.BaseAddress;
        var run = UserTasks(replica, worker);
        await Assert.ThrowsAsync<IOException>(() => run.RunUserAsync(id, proof, async () =>
        {
            var first = run.Current!;
            Assert.Equal(id, first.TaskId);
            Assert.Equal(user, first.Actor);
            writes.Add(first.DecisionId);
            await PermitAsync(admin, await ReaderAsync(admin), "IAM");
            await DeniedAsync(HttpStatusCode.Forbidden, () => submit.SubmitAsync(Guid.NewGuid(), token, default));
            Assert.Equal(user, run.Current!.Actor);
            writes.Add(run.Current.DecisionId);
            throw new IOException("Delivery failed after the last batch.");
        }, default));
        Assert.Null(run.Current);

        Task UnexpectedAsync()
        {
            writes.Add("unexpected");
            return Task.CompletedTask;
        }
        await DeniedAsync(HttpStatusCode.Forbidden, () => run.RunUserAsync(id, proof, UnexpectedAsync, default));
        await DeniedAsync(HttpStatusCode.Forbidden, () => UserTasks(iam, worker).RunUserAsync(id, proof, UnexpectedAsync, default));
        await PermitAsync(admin, await ReaderAsync(admin), "IAM", "Jobs.Export");
        using var isolated = await fixture.ReplicaAsync(iam);
        isolated.BaseAddress = iam.BaseAddress;
        await DeniedAsync(HttpStatusCode.Unauthorized, () => UserTasks(isolated, worker).RunUserAsync(id, proof, UnexpectedAsync, default));
        Assert.Equal(2, writes.Count);
        Assert.Equal(writes[0], writes[1]);
        var log = await admin.GetFromJsonAsync<JsonElement[]>("/api/iam/audit");
        Assert.Contains(log!, e => e.GetProperty("action").GetString() == "TaskDenied" &&
            e.GetProperty("target").GetString() == id.ToString("D") && e.GetProperty("result").GetString() == "拒绝");
        Assert.DoesNotContain(proof, JsonSerializer.Serialize(log));
    }

    [Fact]
    public async Task Cleanup_requires_the_designated_service_and_cannot_inherit_or_replace_the_initiator()
    {
        await using var fixture = new AdminFixture();
        var source = Executor(fixture, "submit", "service");
        var worker = Executor(fixture, "worker", "task");
        var cleanup = Executor(fixture, "cleanup", "task");
        fixture.Settings["Authorization:MachineExecutors:cleanup:Source"] = null;
        fixture.Settings["Authorization:MachineExecutors:cleanup:TaskApi"] = "Jobs.Cleanup";
        fixture.Settings["Authorization:MachineExecutors:cleanup:ClientId"] = "maintenance";
        using var admin = await StartAsync(fixture);
        using var reader = (await fixture.LoginAsync()).Api;
        using var iam = Authority(fixture);
        using var auth = fixture.Auth();
        var role = await ReaderAsync(admin);
        await PermitAsync(admin, role, "IAM", "Jobs.Export", "Jobs.Remove");
        async Task<string> IssueAsync(string clientId)
        {
            var secret = await SecretAsync(await admin.PostAsJsonAsync("/api/iam/machines", new
            {
                name = clientId, clientId, kind = "service", application = "IAM", enabled = true, roleIds = new[] { role }
            }));
            return await AccessTokenAsync(auth, clientId, secret, "IAM");
        }
        var machine = await IssueAsync("maintenance");
        var other = await IssueAsync("sync");
        var expected = (await admin.GetFromJsonAsync<JsonElement>("/api/iam/machines")).GetProperty("items")
            .EnumerateArray().Single(m => m.GetProperty("clientId").GetString() == "maintenance").GetProperty("id").GetGuid();

        var id = Guid.NewGuid();
        var userToken = reader.DefaultRequestHeaders.Authorization!.Parameter!;
        var proof = await UserTasks(iam, source).SubmitAsync(id, userToken, default);
        var user = UserTasks(iam, worker);
        var system = new TaskAuthorization(iam, cleanup, "IAM", "Jobs.Cleanup", "Jobs.Purge", "r1");
        var deleted = new List<Guid>();
        Task CleanAsync()
        {
            Assert.Null(user.Current);
            Assert.True(system.Current!.IsSystem);
            deleted.Add(system.Current.Actor);
            return Task.CompletedTask;
        }

        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task? late = null;
        await Assert.ThrowsAsync<IOException>(() => user.RunUserAsync(id, proof, () =>
        {
            Assert.False(user.Current!.IsSystem);
            late = Task.Run(async () =>
            {
                await done.Task;
                Assert.Null(user.Current);
            });
            throw new IOException();
        }, default));
        done.SetResult();
        await late!;
        await PermitAsync(admin, role, "IAM", "Jobs.Remove");
        await DeniedAsync(HttpStatusCode.Forbidden, () => user.RunUserAsync(id, proof, CleanAsync, default));
        await DeniedAsync(HttpStatusCode.Forbidden, () => user.RunSystemAsync(id, machine, CleanAsync, default));
        await DeniedAsync(HttpStatusCode.Unauthorized, () => system.RunSystemAsync(id, userToken, CleanAsync, default));
        await DeniedAsync(HttpStatusCode.Forbidden, () => system.RunSystemAsync(id, other, CleanAsync, default));
        await system.RunSystemAsync(id, machine, CleanAsync, default);
        Assert.Null(system.Current);
        await PermitAsync(admin, role, "IAM");
        await DeniedAsync(HttpStatusCode.Forbidden, () => system.RunSystemAsync(id, machine, CleanAsync, default));
        Assert.Equal(expected, Assert.Single(deleted));
    }

    private static async Task DeniedAsync(HttpStatusCode status, Func<Task> action)
    {
        var failure = await Assert.ThrowsAsync<HttpRequestException>(action);
        Assert.Equal(status, failure.StatusCode);
    }

    private static TaskAuthorization UserTasks(HttpClient iam, string token) =>
        new TaskAuthorization(iam, token, "IAM", "Jobs.Run", "Jobs.Generate", "r1");

    internal static string Executor(AdminFixture fixture, string name, string stage, string api = "Jobs.Run")
    {
        var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var prefix = $"Authorization:MachineExecutors:{name}:";
        fixture.Settings[prefix + "Application"] = "IAM";
        fixture.Settings[prefix + "Stage"] = stage;
        fixture.Settings[prefix + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        fixture.Settings[prefix + "TaskApi"] = api;
        fixture.Settings[prefix + (stage == "task" ? "Source" : "Worker")] = stage == "task" ? "submit" : "worker";
        return token;
    }

    private static HttpClient Authority(AdminFixture fixture)
    {
        var iam = fixture.Api();
        iam.BaseAddress = new Uri("https://iam.example.org/");
        return iam;
    }

    private static async Task<HttpClient> StartAsync(AdminFixture fixture, EphemeralDataProtectionProvider? keys = null)
    {
        await fixture.StartAsync(configureApi: services => services.AddSingleton(keys ?? new EphemeralDataProtectionProvider()));
        var admin = (await fixture.LoginAsync("admin", fixture.Settings["AdminPassword"],
            newPassword: "New!" + Guid.NewGuid())).Api;
        using var publisher = ManifestTests.Publisher(fixture, "release", "Jobs", "IAM");
        var manifest = JsonSerializer.Deserialize<JsonElement>("""
            {"schemaVersion":"1.0","moduleVersion":"1.0.0","baseRevision":"0",
             "features":[{"code":"Jobs.Export","name":"生成报告"},{"code":"Jobs.Remove","name":"清理"}],"resources":[],
             "apis":[{"code":"Jobs.Run","name":"后台生成","operation":"Jobs.Generate",
               "entryKind":"task","mode":"feature","subjects":["user"],"enabled":true,"uses":[],
               "linkedFeatures":"Jobs.Export","routes":[]},
              {"code":"Jobs.Cleanup","name":"自动清理","operation":"Jobs.Purge",
               "entryKind":"task","mode":"service","subjects":["service"],"enabled":true,"uses":[],
               "linkedFeatures":"Jobs.Remove","routes":[]}]}
            """);
        (await publisher.PutAsJsonAsync("/authorization/v1/applications/IAM/modules/Jobs/manifest", manifest))
            .EnsureSuccessStatusCode();
        await PermitAsync(admin, await ReaderAsync(admin), "IAM", "Jobs.Export");
        return admin;
    }
}
