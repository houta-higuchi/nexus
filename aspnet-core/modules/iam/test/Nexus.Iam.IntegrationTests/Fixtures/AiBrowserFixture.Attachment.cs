using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Time.Testing;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.Worker.BackgroundServices;
using Nexus.TestBase.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    private readonly FakeTimeProvider attachmentClock = new FakeTimeProvider(DateTimeOffset.UtcNow);
    private readonly string[] attachmentOperations =
        ["Attachment.Upload", "Attachment.Reuse", "Attachment.Ask", "Attachment.History", "Attachment.Result",
         "Attachment.Cancel", "Attachment.Replay", "Attachment.Preview", "Attachment.Download", "Attachment.Meter"];
    private readonly string[] attachmentData =
        ["Attachment.Parse", "Attachment.Retrieve", "Attachment.Rerank", "Attachment.Model", "Attachment.Publish", "Attachment.Meter"];
    private readonly string[] attachmentTargets =
        ["FileAttachment.Create", "FileAttachment.Check", "FileAttachment.Content", "FileAttachment.Lines", "FileAttachment.Original"];
    private string[] AttachmentMember
    {
        get { return [.. attachmentOperations.Union(attachmentData), "Attachment.Run"]; }
    }

    public async Task StartAttachmentAsync()
    {
        modelDirectory = Directory.CreateTempSubdirectory("attachment-");
        site.Settings["Authorization:Attachment:Verification:Origin"] = $"https://localhost:{verificationPort}/";
        await StartScopeAsync([.. AttachmentMember, "Attachment.VerifyTask", "Attachment.Purge"], PrepareAttachmentAsync, attachmentClock);
        await SubscribeAttachmentControlAsync();
    }

    public async Task RunAttachmentAsync()
    {
        var result = await WorkerAsync("wake");
        Assert.True(result.GetBoolean(), string.Join(", ", ExecutionSteps.TakeLast(12)));
    }

    private async Task<object> PrepareAttachmentAsync(Guid owner, string database)
    {
        member = owner;
        await PublishAsync("FileAttachment", "r2", "file-attachment", [.. attachmentTargets, "FileAttachment.Expire"]);
        await PrepareAttachmentControlAsync();
        await PermitAsync(owner, "Assistant", AttachmentMember);
        await PermitAsync(owner, "File", attachmentTargets);
        var settings = site.Settings;
        var file = fileEnvironment!.Settings.GetSection("File:Authorization:Attachment");
        file["TenantId"] = Guid.NewGuid().ToString();
        file["Revision"] = ScopeFileRevision;
        const string executors = "Authorization:MachineExecutors:";
        string Executor(string name, string app, string stage, string? profile = null, params string[] operations)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var section = settings.GetSection(executors + name);
            section["Application"] = app;
            section["Stage"] = stage;
            section["Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            if (profile != null) section["AttachmentProfile"] = profile;
            for (var i = 0; i < operations.Length; i++) section["Operations:" + i] = operations[i];
            return token;
        }
        void Grant(int index, Guid role, params string[] purposes)
        {
            var path = $"Grants:{index}:";
            file[path + "RoleId"] = role.ToString();
            file[path + "Scope"] = "global";
            for (var i = 0; i < purposes.Length; i++) file[path + "Purposes:" + i] = purposes[i];
        }
        string[] uses = ["upload", "reuse", "qa", "history", "result", "cancel", "replay", "preview", "download"];
        Grant(0, owner, uses);
        async Task<object> BindAsync(string mode, string[] operations)
        {
            var task = mode == "worker";
            var clientId = "attachment-" + mode;
            var role = await RoleAsync(task ? "AttachmentProcessor" : "AttachmentOnline", "File.Access");
            await PermitAsync(role, "File", operations, true);
            var secret = await MachineAsync(clientId, "Assistant", role);
            var binding = settings.GetSection("Authorization:Attachment:Bindings:" + mode);
            binding["Source"] = mode + "-issue";
            binding["Target"] = mode + "-target";
            binding["Mode"] = task ? "onBehalfTask" : "delegated";
            binding["ClientId"] = clientId;
            binding["RoleId"] = role.ToString();
            binding["SourceRevision"] = "r1";
            binding["TargetRevision"] = ScopeFileRevision;
            binding["LifetimeSeconds"] = "60";
            for (var i = 0; i < operations.Length; i++) binding["Operations:" + i] = operations[i];
            if (task)
            {
                workerRole = role;
                binding["Submit"] = "submit";
                binding["Worker"] = "worker";
                Grant(2, role, "qa");
            }
            else
            {
                onlineRole = role;
                Grant(1, role, uses);
            }
            file[task ? "WorkerClientId" : "OnlineClientId"] = clientId;
            file[task ? "WorkerRoleId" : "OnlineRoleId"] = role.ToString();
            file[task ? "WorkerTarget" : "Target"] = Executor(mode + "-target", "File", "service", "target");
            return new { clientId, secret, credential = Executor(mode + "-issue", "Assistant", "service", "issue") };
        }
        const string verifier = "iam-attachment";
        var roleId = await RoleAsync("AttachmentVerification", "Assistant.Access");
        await PermitAsync(roleId, "Assistant", ["Attachment.VerifyTask"], true);
        var verify = settings.GetSection("Authorization:Attachment:Verification");
        verify["ClientId"] = verifier;
        verify["RoleId"] = roleId.ToString();
        verify["Secret"] = await MachineAsync(verifier, "IAM", roleId);
        settings[executors + "verifier:ClientId"] = verifier;
        var credential = Executor("verifier", "Assistant", "service", "machine", "Attachment.VerifyTask");
        settings[executors + "submit:TaskApi"] = "Attachment.Run";
        settings[executors + "submit:Worker"] = "worker";
        settings[executors + "worker:TaskApi"] = "Attachment.Run";
        settings[executors + "worker:Source"] = "submit";
        settings[executors + "data:Worker"] = "worker";
        settings[executors + "data:Admission"] = "Attachment.Run";
        var config = new
        {
            authority = settings["IAM:Api"], issuer = settings["Issuer"], file = settings["File:Api"],
            sourceRevision = "r1", targetRevision = ScopeFileRevision
        };
        var directory = modelDirectory!.FullName;
        async Task<(string Secret, string Executor)> CleanupAsync(string app, string clientId, string task)
        {
            var role = await RoleAsync(app + "Cleaner", app + ".Access");
            await PermitAsync(role, app, [task], true);
            settings[executors + clientId + ":ClientId"] = clientId;
            settings[executors + clientId + ":TaskApi"] = task;
            return (await MachineAsync(clientId, app, role), Executor(clientId, app, "task"));
        }
        var expiry = await CleanupAsync("File", "expire", "FileAttachment.Expire");
        file["ExpireEnabled"] = "true";
        file["ExpireClientId"] = "expire";
        file["ExpireSecret"] = expiry.Secret;
        file["ExpireExecutor"] = expiry.Executor;
        var purge = await CleanupAsync("Assistant", "purge", "Attachment.Purge");
        purgeSettings = new { config, database, directory, clientId = "purge", secret = purge.Secret, credential = purge.Executor };
        workerSettings = new
        {
            database, config, directory, worker = Executor("worker", "Assistant", "task"),
            data = Executor("data", "Assistant", "task", "taskData", attachmentData),
            issue = await BindAsync("worker", ["FileAttachment.Check", "FileAttachment.Content"])
        };
        return new
        {
            database, config, directory, verificationPort, verify = new { clientId = verifier, roleId, credential },
            site = Executor("site", "Assistant", "service", "site", attachmentOperations),
            submit = Executor("submit", "Assistant", "service"), online = await BindAsync("online", attachmentTargets)
        };
    }

    public async Task AssertAttachmentAuditAsync(CapturedLogs log, string version)
    {
        var records = log.Records.Where(row => row.Any(pair => pair.Key == "Target" && Equals(pair.Value, version)))
            .Select(row => row.ToDictionary(pair => pair.Key, pair => pair.Value)).ToArray();
        foreach (var op in attachmentTargets)
            Assert.Contains(records, row => Equals(row["Operation"], op) && Equals(row["Status"], op == "FileAttachment.Check" ? 204 : 200));
        var create = records.Single(row => Equals(row["Operation"], "FileAttachment.Create"));
        var content = records.Single(row => Equals(row["Operation"], "FileAttachment.Content"));
        Assert.NotEqual(create["Machine"], content["Machine"]);
        Assert.Equal(create["Actor"], content["Actor"]);
        Assert.True(ExecutionSteps.Count(step => step == "verify 204") >= 4);
        var audit = await AdminAsync("audit?decisionId=" + create["DecisionId"]);
        var hops = audit.EnumerateArray().Where(row => row.GetProperty("action").GetString() == "DelegatedCallAllowed")
            .Select(row => JsonSerializer.Deserialize<JsonElement>(row.GetProperty("after").GetString()!))
            .Where(row => row.GetProperty("operation").GetString() == "FileAttachment.Create").ToArray();
        Assert.Equal(2, hops.Select(row => row.GetProperty("decisionId").GetString()).Distinct().Count());
        Assert.Single(hops.Select(row => row.GetProperty("chainId").GetString()).Distinct());
        foreach (var sensitive in new[] { "校验.txt", "E001", proofs["/api/ai/private-attachments"].Parameter! })
        {
            Assert.DoesNotContain(sensitive, audit.ToString());
            Assert.DoesNotContain(log.Messages, message => message.Contains(sensitive));
        }
    }

    public Task RevokeAttachmentAsync(string? operation) =>
        PermitAsync(member, "Assistant", AttachmentMember.Except(["Attachment." + operation]).ToArray());

    public async Task RevokeOriginalAsync(Func<Task> download)
    {
        InjectModelFault("hold");
        var transfer = download();
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            while (!ExecutionSteps.Contains("issued"))
            {
                Assert.False(transfer.IsCompleted);
                await Task.Delay(50, timeout.Token);
            }
            await PermitAsync(onlineRole, "File", attachmentTargets.Except(["FileAttachment.Original"]).ToArray(), true);
        }
        finally
        {
            InjectModelFault("continue");
        }
        await transfer;
        await PermitAsync(onlineRole, "File", attachmentTargets, true);
    }

    private object? purgeSettings;

    public void MoveAttachmentClock(long deadline, bool atDeadline)
    {
        if (!atDeadline) Assert.Equal(86400000, deadline - attachmentClock.GetUtcNow().ToUnixTimeMilliseconds());
        var instant = deadline - (atDeadline ? 0 : 1);
        attachmentClock.SetUtcNow(DateTimeOffset.FromUnixTimeMilliseconds(instant));
        System.IO.File.WriteAllText(Path.Combine(modelDirectory!.FullName, "time"), instant.ToString());
    }

    public async Task SweepAttachmentsAsync(CapturedLogs log, int count)
    {
        using var scope = fileApp.Services.CreateScope();
        var job = ActivatorUtilities.CreateInstance<AssistantExpiryJob>(scope.ServiceProvider);
        var settings = fileEnvironment!.Settings.GetSection("File:Authorization:Attachment");
        var original = settings["ExpireSecret"];
        settings["ExpireSecret"] = new string('x', 64);
        await Assert.ThrowsAsync<InvalidOperationException>(() => job.RunAsync(attachmentClock.GetUtcNow(), default));
        settings["ExpireSecret"] = original;
        await job.RunAsync(attachmentClock.GetUtcNow(), default);
        await job.RunAsync(attachmentClock.GetUtcNow(), default);
        var counts = log.Records.Where(row => row.Any(pair => pair.Key == "Operation" && Equals(pair.Value, "FileAttachment.Expire")))
            .Select(row => (int)row.Single(pair => pair.Key == "Count").Value!).ToArray();
        Assert.Equal(new[] { count, 0 }, counts);
        Assert.False((await WorkerAsync("purge", "interrupt")).GetBoolean());
        Assert.Equal(count, (await WorkerAsync("purge")).GetInt32());
        Assert.Equal(0, (await WorkerAsync("purge")).GetInt32());
    }
}
