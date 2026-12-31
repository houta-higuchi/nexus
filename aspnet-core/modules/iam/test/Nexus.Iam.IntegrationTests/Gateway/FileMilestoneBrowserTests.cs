using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;
using static Nexus.Iam.IntegrationTests.Fixtures.FileHistoryRequests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileMilestoneBrowserTests
{
    private const string Conversations = "/api/ai/file-qa/conversations";
    private const string Runs = "/api/ai/file-qa/runs/";
    private const string Tasks = "/api/ai/file-qa/tasks";

    public FileMilestoneBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Original_page_and_answer_survive_worker_restart_and_duplicate_wakes()
    {
        using var log = new CapturedLogs();
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartMilestoneAsync();
        site.CaptureFileAudit(log);
        await using var context = await site.NewContextAsync();
        var (page, run, body) = await site.AskWaitingAsync(context, "bob", "E001 上限是多少", "sample.pdf · V3");
        var original = page.Url;
        var conversation = Conversations + "/" +
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(original).Query)["fileConversation"].Single();
        var scope = Parse(body).GetProperty("scope");
        Assert.Equal("selectedOnly", scope.GetProperty("mode").GetString());
        var selected = Assert.Single(scope.GetProperty("files").EnumerateArray());
        var file = selected.GetProperty("fileId").GetGuid();
        var version = selected.GetProperty("versionId").GetGuid();
        var waiting = await FetchAsync(page, run + "/events");
        Assert.Contains("WaitingForTask", waiting);
        Assert.DoesNotContain("terminal", waiting);
        var job = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray());
        await using var second = await site.NewContextAsync();
        var (peer, waitingRun, _) = await site.AskWaitingAsync(second, "alice", label: "sample.pdf · V3");
        await peer.GotoAsync(await peer.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        var delayed = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray(),
            item => !JsonElement.DeepEquals(item, job));
        var prefix = $"/internal/file/files/{file}/versions/{version}/qa/";
        // 原进程完成文字层解析但尚未提交结果时退出，租约有效期间不得再次领取。
        var interrupted = site.WorkerAsync("interrupt-parse", new[] { job });
        try
        {
            using var pause = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            while (!site.ExecutionSteps.Contains("interrupt-parse"))
            {
                Assert.False(interrupted.IsCompleted, string.Join(" ", site.ExecutionSteps.TakeLast(10)));
                await Task.Delay(100, pause.Token);
            }
            Assert.Contains("WaitingForTask", await FetchAsync(page, run + "/events"));
            await page.GotoAsync(await page.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        }
        finally
        {
            site.InjectModelFault("continue");
        }
        var stopped = await interrupted;
        Assert.Equal(version, stopped.GetProperty("versionId").GetGuid());
        Assert.Equal(job.GetProperty("taskId").GetGuid(), stopped.GetProperty("taskId").GetGuid());
        Assert.Equal(prefix + "content 200", Assert.Single(site.WorkerReads));
        Assert.False(Assert.Single((await site.WorkerAsync("wake", new[] { job })).EnumerateArray()).GetBoolean());
        await site.PublishNextAsync();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(95));
        while (!(await site.WorkerAsync("pending")).EnumerateArray().Any(item => JsonElement.DeepEquals(item, job)))
            await Task.Delay(3000, deadline.Token);
        // 新进程按原任务接管。同版解析成功后，向两个不同进程重复投递实际完成通知。
        var ready = await site.WorkerAsync("notify-ready", new[] { job });
        Assert.True(JsonElement.DeepEquals(job, ready));
        Assert.Empty(site.ModelCalls);
        Assert.Equal([prefix + "content 200", prefix + "content 200"], site.WorkerReads);
        var wakes = await Task.WhenAll(site.WorkerAsync("wake", new[] { ready, ready }), site.WorkerAsync("wake", new[] { ready }));
        Assert.Single(wakes.SelectMany(result => result.EnumerateArray()), value => value.GetBoolean());
        await site.VerifyWorkerContentAsync(log, job, 2);
        await site.VerifyWorkerCheckAsync(log, job, true);
        Assert.Equal(2, site.WorkerReads.Length);
        Assert.All(site.WorkerCalls, call => Assert.StartsWith(prefix, call.GetProperty("path").GetString()));
        var model = Assert.Single(site.ModelCalls);
        var part = Assert.Single(Parse(model).EnumerateArray(), p => p.GetProperty("kind").GetString() == "document");
        var candidate = Parse(part.GetProperty("content").GetString()!);
        Assert.Equal(file, candidate.GetProperty("fileId").GetGuid());
        Assert.Equal(version, candidate.GetProperty("versionId").GetGuid());
        Assert.Contains("75℃", candidate.GetProperty("excerpt").GetString());
        var evidence = candidate.GetProperty("evidenceId").GetString()!;
        var received = Assert.Single(site.WorkerModelReceipts);
        Assert.Equal(job.GetProperty("taskId").GetGuid(), received.GetProperty("taskId").GetGuid());
        Assert.Equal(evidence, Assert.Single(received.GetProperty("evidenceIds").EnumerateArray()).GetString());
        await site.RestartAssistantAsync();
        await page.GotoAsync(original);
        var snapshot = Parse(await FetchAsync(page, run));
        Assert.Equal(run, Runs + snapshot.GetProperty("runId").GetGuid());
        Assert.Equal("Completed", snapshot.GetProperty("state").GetString());
        Assert.Equal("3", snapshot.GetProperty("sequence").GetString());
        var segment = Assert.Single(snapshot.GetProperty("segments").EnumerateArray());
        Assert.Equal(evidence, Assert.Single(segment.GetProperty("evidenceIds").EnumerateArray()).GetString());
        Assert.Contains("75℃", segment.GetProperty("text").GetString());
        var resumed = await FetchAsync(page, run + "/events", after: "1");
        Assert.Equal(waiting + resumed, await FetchAsync(page, run + "/events"));
        foreach (var fragment in new[] { "id: 2\nevent: answer", "id: 3\nevent: terminal", "75℃" })
            Assert.Equal(2, resumed.Split(fragment).Length);
        Assert.Contains(evidence, resumed);
        Assert.Contains(snapshot.GetProperty("outputMessageId").GetString()!, resumed);
        Assert.Empty(await FetchAsync(page, run + "/events", after: "3"));
        var notice = Assert.Single(Parse(await FetchAsync(page, Tasks)).EnumerateArray());
        Assert.Equal(run, Runs + notice.GetProperty("runId").GetGuid());
        Assert.Equal(conversation, Conversations + "/" + notice.GetProperty("conversationId").GetGuid());
        Assert.Equal("Completed", notice.GetProperty("state").GetString());
        Assert.True(notice.GetProperty("unread").GetBoolean());
        var citation = run + "/evidence/" + evidence;
        var details = Parse(await FetchAsync(page, citation));
        Assert.True(JsonElement.DeepEquals(selected, details.GetProperty("source")));
        Assert.Equal(32, details.GetProperty("locator").GetProperty("page").GetInt32());
        await page.GetByRole(AriaRole.Button, new() { Name = "sample.pdf · V3 · 第 32 页" }).First.WaitForAsync();
        var screen = await page.Locator("body").InnerTextAsync();
        Assert.Equal(2, screen.Split("75℃").Length);
        foreach (var marker in new[] { "60℃", "85℃", "E002", "95℃", "80℃", "private.pdf" })
            Assert.DoesNotContain(marker, screen + resumed + model);
        var preview = await FilePdfBrowserTests.OpenPageAsync(page, site);
        Assert.Equal(citation + "/preview", new Uri(preview.Url).AbsolutePath);
        await site.VerifyPageAuditAsync("DelegatedCallAllowed");
        Assert.StartsWith("%PDF-", await page.EvaluateAsync<string>(
            "async url => (await (await fetch(url)).text()).slice(0, 5)", citation + "/download"));
        Assert.Equal($"/internal/file/files/{file}/versions/{version}/download", site.DownloadPath);
        await site.VerifyDownloadAuditAsync("DelegatedCallAllowed");
        Assert.False(Assert.Single((await site.WorkerAsync("wake", new[] { job })).EnumerateArray()).GetBoolean());
        var input = page.GetByLabel("输入问题");
        await input.FillAsync("事故原因是什么？");
        await input.PressAsync("Enter");
        await page.GetByText("证据不足", new() { Exact = false }).First.WaitForAsync();
        Assert.Single(site.ModelCalls);
        var latest = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "另询最新版本" }).ClickAsync(),
            r => r.Url.EndsWith("/latest", StringComparison.Ordinal));
        Assert.Equal(200, latest.Status);
        await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).GetByText("sample.pdf · V4").WaitForAsync();
        Assert.NotEqual(original, page.Url);
        await input.FillAsync("E001 上限是多少");
        var submission = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, submission.Status);
        var latestRun = Runs + (await submission.JsonAsync())!.Value.GetProperty("runId").GetGuid();
        await page.GetByRole(AriaRole.Article).GetByText("正在解析资料，可关闭页面").WaitForAsync();
        Assert.Single(site.ModelCalls);
        var current = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray(),
            item => !JsonElement.DeepEquals(item, delayed));
        Assert.True(Assert.Single((await site.WorkerAsync("wake", new[] { current })).EnumerateArray()).GetBoolean());
        await page.GetByText("sample.pdf · V4 · 第 32 页", new() { Exact = false }).First.WaitForAsync();
        Assert.Contains("80℃", await FetchAsync(page, latestRun));
        Assert.DoesNotContain("75℃", site.ModelCalls.Last());
        Assert.Contains("80℃", site.ModelCalls.Last());
        await page.GotoAsync(original);
        Assert.Contains("75℃", await FetchAsync(page, run));
        Assert.Equal(2, site.ModelCalls.Length);
        Assert.Equal(3, site.WorkerReads.Length);

        await RevokeAsync(site, log, page, peer, delayed, waitingRun, conversation, run, citation, version, snapshot);
    }

    private static async Task RevokeAsync(AiBrowserFixture site, CapturedLogs log, IPage page,
        IPage peer, JsonElement delayed, string waitingRun, string conversation, string run,
        string citation, Guid version, JsonElement snapshot)
    {
        var messages = conversation + "/messages";
        var regenerate = new JsonObject
        {
            ["intent"] = "regenerate", ["requestId"] = Guid.NewGuid(),
            ["parentMessageId"] = snapshot.GetProperty("outputMessageId").GetGuid()
        };
        var branch = Runs + Parse(await FetchAsync(page, messages, 202, command: regenerate.ToJsonString()))
            .GetProperty("runId").GetGuid();
        Assert.NotEqual(run, branch);
        Assert.Contains("75℃", await FetchAsync(page, branch));
        Assert.Contains("75℃", await FetchAsync(page, Conversations + "?q=75"));
        Assert.Equal(3, site.ModelCalls.Length);
        Assert.Contains("WaitingForTask", await FetchAsync(peer, waitingRun));
        await site.RevokeManualGrantAsync(version, "qa");
        Assert.True(Assert.Single((await site.WorkerAsync("reconcile")).EnumerateArray()).GetBoolean());
        await site.VerifyWorkerCheckAsync(log, delayed, false);
        await site.RestartAssistantAsync();
        Assert.Empty((await site.WorkerAsync("pending")).EnumerateArray());
        Assert.False(Assert.Single((await site.WorkerAsync("wake", new[] { delayed })).EnumerateArray()).GetBoolean());
        foreach (var path in new[] { run, branch, run + "/events", branch + "/events", citation,
                                      citation + "/preview", citation + "/download" })
            Hidden(await FetchAsync(page, path, 403));
        Hidden(await FetchAsync(page, run + "/events", 403, after: "1"));
        Hidden(await FetchAsync(peer, waitingRun, 403));
        Hidden(await FetchAsync(peer, waitingRun + "/events", 403));
        Hidden(await FetchAsync(page, conversation, 404));
        regenerate["requestId"] = Guid.NewGuid();
        Hidden(await FetchAsync(page, messages, 404, command: regenerate.ToJsonString()));
        foreach (var path in new[] { Conversations + "?q=75", Conversations, Tasks })
            Assert.Equal("[]", await FetchAsync(page, path));
        Assert.Equal(3, site.ModelCalls.Length);
        Assert.Equal(3, site.WorkerReads.Length);
        await page.ReloadAsync();
        await page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "重新选择" }).WaitForAsync();
        Assert.DoesNotContain("75℃", await page.Locator("body").InnerTextAsync());
    }

    private static void Hidden(string body)
    {
        Assert.All(Parse(body).EnumerateObject(), field =>
            Assert.Contains(field.Name, new[] { "code", "correlationId" }));
    }

    [AiBrowserFact]
    public async Task Amended_run_recovers_once_without_notification_and_cancelled_peer_stays_stopped()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartSteeringAsync();
        await using var context = await site.NewContextAsync();
        var (page, run, _) = await site.AskWaitingAsync(context, "bob", "E002 上限");
        var original = page.Url;
        var job = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray());
        await using var other = await site.NewContextAsync();
        var (peer, cancelled, _) = await site.AskWaitingAsync(other, "alice");
        var queued = (await site.WorkerAsync("pending")).EnumerateArray().ToArray();
        Assert.Equal(2, queued.Length);
        var stop = await peer.RunAndWaitForResponseAsync(
            () => peer.GetByRole(AriaRole.Button, new() { Name = "停止任务" }).ClickAsync(),
            r => r.Url.EndsWith(cancelled + "/commands", StringComparison.Ordinal));
        Assert.Equal(202, stop.Status);
        await peer.GetByRole(AriaRole.Article).GetByText("任务已停止").WaitForAsync();
        var commands = run + "/commands";
        await page.GetByLabel("输入问题").FillAsync("更正为 E001");
        var steer = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "立即补充" }).ClickAsync(),
            r => r.Url.EndsWith(commands, StringComparison.Ordinal));
        Assert.Equal(202, steer.Status);
        var body = steer.Request.PostData!;
        var receipt = Parse(await FetchAsync(page, commands, 202, command: body));
        Assert.NotEqual(Guid.Empty, receipt.GetProperty("commandId").GetGuid());
        Assert.True(JsonElement.DeepEquals((await steer.JsonAsync())!.Value, receipt));
        Assert.Equal(202, await site.DirectPostAsync(commands, Parse(body)));
        var extra = JsonSerializer.Serialize(new { requestId = Guid.NewGuid(), action = "steer", text = "仅列出条款" });
        var added = await FetchAsync(page, commands, 202, command: extra);
        Assert.Equal(added, await FetchAsync(page, commands, 202, command: extra));
        await site.RevokeSteeringAsync();
        var arrivals = site.Count(commands);
        await FetchAsync(page, commands, 403, command: body);
        Assert.Equal(arrivals, site.Count(commands));
        Assert.Equal(403, await site.DirectPostAsync(commands, Parse(body)));
        Assert.Contains("WaitingForTask", await FetchAsync(page, run));
        var waiting = await FetchAsync(page, run + "/events");
        Assert.StartsWith("id: 1\nevent: state", waiting);
        Assert.Contains("WaitingForTask", waiting);
        Assert.DoesNotContain("event: answer", waiting);
        Assert.DoesNotContain("event: terminal", waiting);
        Assert.Empty(site.ModelCalls);
        Assert.Empty(site.WorkerReads);
        await page.GotoAsync(await page.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        await site.RestartAssistantAsync();
        // No completion message. Only the registered task can be found by a fresh Worker.
        Assert.True(Assert.Single((await site.WorkerAsync("reconcile")).EnumerateArray()).GetBoolean());
        await page.GotoAsync(original);
        await page.GetByText("sample.txt · V3 · 第 4 行", new() { Exact = false }).WaitForAsync();
        var answer = await FetchAsync(page, run);
        Assert.Contains("75℃", answer);
        Assert.DoesNotContain("85℃", answer);
        var input = Parse(Assert.Single(site.ModelCalls));
        var prompt = Assert.Single(input.EnumerateArray(), p => p.GetProperty("kind").GetString() == "user")
            .GetProperty("content").GetString()!;
        Assert.DoesNotContain("E002", prompt);
        Assert.Equal(2, prompt.Split("E001").Length);
        Assert.Equal(2, prompt.Split("仅列出条款").Length);
        Assert.Equal(job.GetProperty("taskId").GetGuid(), Assert.Single(site.WorkerModelReceipts).GetProperty("taskId").GetGuid());
        Assert.All((await site.WorkerAsync("wake", queued)).EnumerateArray(), accepted => Assert.False(accepted.GetBoolean()));
        Assert.Empty((await site.WorkerAsync("reconcile")).EnumerateArray());
        var snapshot = Parse(answer);
        Assert.Equal(run, Runs + snapshot.GetProperty("runId").GetGuid());
        Assert.Equal("Completed", snapshot.GetProperty("state").GetString());
        Assert.Equal("3", snapshot.GetProperty("sequence").GetString());
        var segment = Assert.Single(snapshot.GetProperty("segments").EnumerateArray());
        var resumed = await FetchAsync(page, run + "/events", after: "1");
        Assert.Equal(waiting + resumed, await FetchAsync(page, run + "/events"));
        Assert.Collection(resumed.Split("\n\n", StringSplitOptions.RemoveEmptyEntries),
            frame =>
            {
                Assert.StartsWith("id: 2\nevent: answer", frame);
                Assert.Equal(2, frame.Split("75℃").Length);
                Assert.DoesNotContain("85℃", frame);
                Assert.Contains(Assert.Single(segment.GetProperty("evidenceIds").EnumerateArray()).GetString()!, frame);
            },
            frame =>
            {
                Assert.StartsWith("id: 3\nevent: terminal", frame);
                Assert.Contains("Completed", frame);
                Assert.Contains(snapshot.GetProperty("outputMessageId").GetString()!, frame);
            });
        Assert.Empty(await FetchAsync(page, run + "/events", after: "3"));
        Assert.Equal(answer, await FetchAsync(page, run));
        Assert.Contains("Cancelled", await FetchAsync(peer, cancelled));
        var replay = await FetchAsync(peer, cancelled + "/events");
        Assert.DoesNotContain("event: answer", replay);
        Assert.Equal(2, replay.Split("event: terminal").Length);
        Assert.Single(site.ModelCalls);
        Assert.Single(site.WorkerReads);
    }

    private static JsonElement Parse(string text) => JsonSerializer.Deserialize<JsonElement>(text);
}
