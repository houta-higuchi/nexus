using System.Diagnostics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Gateway;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal sealed partial class AiBrowserFixture
{
    public async Task<(IPage Page, string Run, string Body)> AskWaitingAsync(IBrowserContext context, string name,
        string question = "E001 上限", string label = "sample.txt · V3")
    {
        var page = await LoginToIamAsync(context, name);
        await page.GotoAsync(FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = label }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(Home + "?fileConversation=*");
        await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).WaitForAsync();
        var input = page.GetByLabel("输入问题");
        Assert.True(await input.IsVisibleAsync(), "未就绪资料应允许正式提交任务");
        await input.FillAsync(question);
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        await page.GetByRole(AriaRole.Article).GetByText("正在解析资料，可关闭页面").WaitForAsync();
        return (page, run, reply.Request.PostData!);
    }

    private string[] ReadLines(string name)
    {
        var path = Path.Combine(modelDirectory!.FullName, name);
        return System.IO.File.Exists(path) ? System.IO.File.ReadAllLines(path) : [];
    }

    private bool steering;

    public Task StartSteeringAsync()
    {
        steering = true;
        return StartWaitAsync();
    }

    public Task RevokeSteeringAsync() =>
        PermitAsync(member, "Assistant", AssistantFeatures.Except(["Assistant.FileQa.Steer"]).ToArray());

    public JsonElement[] WorkerModelReceipts
    {
        get { return ReadLines("worker-model").Select(line => JsonSerializer.Deserialize<JsonElement>(line)).ToArray(); }
    }

    public string[] ExecutionSteps { get { return ReadLines("steps"); } }
    public string[] WorkerReads { get { return ReadLines("reads"); } }
    public string[] ModelCalls { get { return ReadLines("input"); } }

    public Task RevokeTaskSortAsync() => PermitAsync(member, "Assistant", AssistantFeatures, taskSort: false);

    public Task AllowAnswerTaskAsync(bool allow) =>
        PermitAsync(member, "Assistant", allow ? AssistantFeatures : AssistantFeatures.Except(["RunFileQa"]).ToArray());

    public async Task DisableAliceAsync()
    {
        var alice = (await AdminAsync("users?userName=alice")).GetProperty("items")[0].GetProperty("id");
        await AdminAsync($"users/{alice}/active", "PUT", new { isActive = false });
    }

    private readonly int verificationPort = BrowserFixture.Port();
    private Guid workerRole;
    private object? workerSettings;
    private string AssistantRevision { get { return waiting ? "r3" : "r2"; } }

    private async Task<object> ConfigureJobsAsync(IConfiguration file, string[] read, string database)
    {
        var settings = site.Settings;
        workerRole = await RoleAsync("Processor", "File.Access");
        await PermitAsync(workerRole, "File", read, true);
        var verifyRole = await RoleAsync("TaskCheck", "Assistant.Access");
        await PermitAsync(verifyRole, "Assistant", ["Assistant.FileQa.VerifyTask"], true);

        async Task<string> SecretAsync(string clientId, string app, Guid roleId)
        {
            var client = await AdminAsync("machines", "POST", new
            {
                clientId, application = app, name = clientId, kind = "service", enabled = true, roleIds = new[] { roleId }
            });
            return client.GetProperty("secret").GetString()!;
        }

        string TaskKey(string name, string stage, string peer, string value)
        {
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            var path = "Authorization:MachineExecutors:" + name + ":";
            settings[path + "Application"] = "Assistant";
            settings[path + "Stage"] = stage;
            settings[path + "TaskApi"] = "FileQa.Run";
            settings[path + peer] = value;
            settings[path + "Sha256"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
            return token;
        }

        const string verify = "Authorization:FileQa:Verification:";
        const string client = "iam-assistant";
        settings[verify + "ClientId"] = client;
        settings[verify + "Secret"] = await SecretAsync(client, "IAM", verifyRole);
        settings[verify + "RoleId"] = verifyRole.ToString();
        var credential = OnlineDelegationTests.Credential(settings, "verifier", "machine", "Assistant");
        settings["Authorization:MachineExecutors:verifier:ClientId"] = client;
        settings["Authorization:MachineExecutors:verifier:Operations:0"] = "FileQa.VerifyTask";

        const string key = "Authorization:FileQa:Bindings:worker:";
        const string id = "worker-qa";
        settings[key + "Source"] = "worker-issue";
        settings[key + "Target"] = "worker-target";
        settings[key + "Submit"] = "qaSubmit";
        settings[key + "Worker"] = "qaWorker";
        settings[key + "ClientId"] = id;
        settings[key + "Mode"] = "onBehalfTask";
        settings[key + "Purpose"] = "qa";
        settings[key + "LifetimeSeconds"] = "60";
        settings[key + "RoleId"] = workerRole.ToString();
        settings[key + "SourceRevision"] = AssistantRevision;
        settings[key + "TargetRevision"] = FileRevision;
        for (var i = 0; i < FileEntries.Length; i++) settings[key + "Operations:" + i] = FileEntries[i];
        file["File:Authorization:WorkerClientId"] = id;
        file["File:Authorization:WorkerRoleId"] = workerRole.ToString();
        file["File:Authorization:WorkerTarget"] = OnlineDelegationTests.Credential(settings, "worker-target", "target", "File");
        var submit = TaskKey("qaSubmit", "service", "Worker", "qaWorker");
        var worker = TaskKey("qaWorker", "task", "Source", "qaSubmit");
        var data = OnlineDelegationTests.Credential(settings, "answerData", "taskData", "Assistant");
        const string local = "Authorization:MachineExecutors:answerData:";
        settings[local + "Stage"] = "task";
        settings[local + "Admission"] = "FileQa.Run";
        settings[local + "Worker"] = "qaWorker";
        string[] operations = ["FileQa.Parse", "FileQa.Retrieve", "FileQa.Tool", "FileQa.Model", "FileQa.Publish"];
        if (verifyRevocation) operations = [.. operations, "FileQa.Rerank"];
        for (var i = 0; i < operations.Length; i++) settings[local + "Operations:" + i] = operations[i];
        workerSettings = new
        {
            database, authority = settings["IAM:Api"], issuer = settings["Issuer"], file = settings["File:Api"],
            sourceRevision = AssistantRevision, targetRevision = FileRevision, worker, data,
            issue = new
            {
                clientId = id, secret = await SecretAsync(id, "Assistant", workerRole),
                credential = OnlineDelegationTests.Credential(settings, "worker-issue", "issue", "Assistant")
            },
            launch = new { modelDirectory = modelDirectory!.FullName, pageReader = pdf == null ? null : ReaderRoot, waiting }
        };
        return new { submit, verifier = new { clientId = client, credential } };
    }

    public async Task<JsonElement> WorkerAsync(string action, object? input = null)
    {
        var trust = Path.GetTempFileName();
        try
        {
            using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
            store.Open(OpenFlags.ReadOnly);
            await System.IO.File.WriteAllTextAsync(trust, string.Join("\n", store.Certificates.Cast<X509Certificate2>()
                .Where(c => c.Subject == "CN=localhost" && c.Extensions.Any(e => e.Oid?.Value == "1.3.6.1.4.1.311.84.1.1"))
                .Select(c => c.ExportCertificatePem())));
            var script = module == "Attachment" ? "attachment-host" : "file-wake";
            var start = new ProcessStartInfo("node", $"services/ai-api/test/{script}.mjs")
            {
                WorkingDirectory = Path.Combine(root, "nodejs"),
                RedirectStandardInput = true, RedirectStandardOutput = true, UseShellExecute = false
            };
            start.Environment["NODE_EXTRA_CA_CERTS"] = trust;
            using var process = Process.Start(start)!;
            var settings = action switch
            {
                "sources" => sourceSettings,
                "purge" => purgeSettings,
                _ => workerSettings
            };
            await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(new { settings, action, input }));
            process.StandardInput.Close();
            var value = await process.StandardOutput.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(90));
            await process.WaitForExitAsync();
            Assert.Equal(0, process.ExitCode);
            return JsonSerializer.Deserialize<JsonElement>(value);
        }
        finally
        {
            System.IO.File.Delete(trust);
        }
    }
}
