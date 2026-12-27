using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Logging;
using Xunit;
using static Nexus.Iam.IntegrationTests.Fixtures.FileHistoryRequests;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileRevocationBrowserTests
{
    public FileRevocationBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Waiting_tasks_must_recheck_before_rerank_and_delivery()
    {
        using var log = new CapturedLogs();
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartRevocationAsync(log);
        await using var broad = await site.NewContextAsync();
        var alice = await site.LoginToIamAsync(broad, "alice");
        await alice.GotoAsync(site.FileHome + "#/file-qa");
        foreach (var label in new[] { "sample.txt · V3", "guide-5.txt · V1" })
            await alice.Locator("article").Filter(new() { HasText = label })
                .GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
        var launch = await alice.RunAndWaitForResponseAsync(
            () => alice.GetByRole(AriaRole.Region, new() { Name = "已选资料" }).Locator("button.ant-btn-primary").ClickAsync(),
            site.FileHome + "api/file/assistant-launches");
        Assert.Equal(200, launch.Status);
        var selection = JsonNode.Parse(launch.Request.PostData!)!;
        await alice.WaitForURLAsync(site.Home + "?fileConversation=*");
        var input = alice.GetByLabel("输入问题");
        await input.FillAsync("E001 上限");
        var response = await alice.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, response.Status);
        var original = "/api/ai/file-qa/runs/" + (await response.JsonAsync())!.Value.GetProperty("runId").GetGuid();
        await alice.GetByRole(AriaRole.Article).GetByText("正在解析资料，可关闭页面").WaitForAsync();
        await alice.GotoAsync(await alice.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        var warm = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray());
        await using var browser = await site.NewContextAsync();
        var (page, run, body) = await site.AskWaitingAsync(browser, "bob");
        var conversation = "/api/ai/file-qa/conversations/" +
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(page.Url).Query)["fileConversation"].Single();
        await page.GotoAsync(await page.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        await using var admin = await site.NewContextAsync();
        var editor = await site.GrantEditorAsync(admin);
        var aliceId = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(alice, "/bff/user")).GetProperty("userId").GetGuid();
        var bobId = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(page, "/bff/user")).GetProperty("userId").GetGuid();
        Assert.NotEqual(aliceId, bobId);
        var metadata = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(page, conversation));
        var version = metadata.GetProperty("launchFiles")[0].GetProperty("versionId").GetGuid();
        var command = JsonNode.Parse(body)!;
        var runs = new List<string> { run };
        var stages = new[] { "Waiting", "Resume", "Retry", "Tool", "Rerank", "Model", "Publish", "RerankFeature", "Delivery" };
        foreach (var _ in stages)
        {
            command["requestId"] = Guid.NewGuid();
            var reply = await FetchAsync(page, conversation + "/messages", 202, command: command.ToJsonString());
            runs.Add("/api/ai/file-qa/runs/" + JsonSerializer.Deserialize<JsonElement>(reply).GetProperty("runId").GetGuid());
        }
        // 已就绪后新问题会立即作答。两人先登记等待，只恢复 Alice，让 Bob 的任务复用已热的 V3。
        Assert.Empty(site.WorkerReads);
        await site.WorkerAsync("probe:allowed", new[] { warm });
        foreach (var value in new[] { await FetchAsync(alice, original), Assert.Single(site.RerankCalls), Assert.Single(site.ModelCalls) })
        {
            Assert.Contains("75℃", value);
            Assert.Contains("55℃", value);
            Assert.DoesNotContain("85℃", value);
        }
        await site.VerifyWorkerContentAsync(log, warm, 2, aliceId);
        await site.VerifyWorkerCheckAsync(log, warm, true, aliceId);
        Assert.Equal(version, selection["items"]![0]!["versionId"]!.GetValue<Guid>());
        var files = await browser.NewPageAsync();
        await files.GotoAsync(site.FileHome + "#/file-qa");
        await files.GetByText("sample.txt · V3").First.WaitForAsync();
        var allowed = await FetchAsync(files, "/api/file/qa/files");
        Assert.Contains("sample.txt", allowed);
        Assert.DoesNotContain("guide-5.txt", allowed);
        var restricted = selection["items"]![1]!;
        var reads = site.WorkerReads;
        Assert.Equal(2, reads.Length);
        foreach (var item in selection["items"]!.AsArray())
            Assert.Contains($"/internal/file/files/{item!["fileId"]}/versions/{item["versionId"]}/qa/content 200", reads);
        void CheckScope(string value, bool revoked = false)
        {
            foreach (var marker in new[] { "guide-5.txt", "55℃", "85℃", restricted["fileId"]!.ToString(), restricted["versionId"]!.ToString() })
                Assert.DoesNotContain(marker, value);
            if (revoked)
                foreach (var marker in new[] { "sample.txt", "75℃", version.ToString() }) Assert.DoesNotContain(marker, value);
        }
        selection["requestId"] = Guid.NewGuid();
        const string start = "/api/file/assistant-launches";
        CheckScope(await FetchAsync(files, start, 404, command: selection.ToJsonString()));
        CheckScope(await FetchAsync(page, original, 404), true);
        selection["items"]!.AsArray().RemoveAt(1);
        selection["requestId"] = Guid.NewGuid();
        Assert.Contains("launchId", await FetchAsync(files, start, command: selection.ToJsonString()));
        await site.RevokeManualGrantAsync(editor, version, "qa");
        selection["requestId"] = Guid.NewGuid();
        CheckScope(await FetchAsync(files, start, 404, command: selection.ToJsonString()), true);
        await site.RestoreManualGrantAsync(editor, "qa");
        await files.CloseAsync();
        var tasks = (await site.WorkerAsync("pending")).EnumerateArray().ToArray();
        Assert.Equal(runs.Count, tasks.Length);
        await site.WorkerAsync("probe:allowed", new[] { tasks[0] });
        foreach (var value in new[] { await FetchAsync(page, run), await FetchAsync(page, run + "/events"),
            Assert.Single(site.RerankCalls.Skip(1)), Assert.Single(site.ModelCalls.Skip(1)) })
        {
            Assert.Contains("75℃", value);
            CheckScope(value);
        }
        await site.VerifyWorkerCheckAsync(log, tasks[0], true, bobId);
        await site.VerifyRerankDecisionAsync(true);
        for (var i = 1; i < runs.Count; i++)
        {
            var stage = stages[i - 1];
            var reranks = site.RerankCalls.Length;
            var calls = site.ModelCalls.Length;
            var job = new[] { tasks[i] };
            Assert.Contains("WaitingForTask", await FetchAsync(page, runs[i]));
            if (stage == "RerankFeature")
            {
                await site.AllowRerankAsync(false);
                await site.WorkerAsync("probe:denied", job);
                await site.VerifyRerankDecisionAsync(false);
                await site.VerifyWorkerCheckAsync(log, tasks[i], true, bobId);
                await site.AllowRerankAsync(true);
            }
            else
            {
                if (stage == "Retry")
                {
                    var before = site.WorkerCalls.Length;
                    Assert.Equal("unavailable", (await site.WorkerAsync("lose-admission", job)).GetString());
                    Assert.Equal(before, site.WorkerCalls.Length);
                    Assert.Contains("WaitingForTask", await FetchAsync(page, runs[i]));
                }
                if (stage == "Resume")
                {
                    var ready = await site.WorkerAsync("notify-ready", job);
                    Assert.True(JsonElement.DeepEquals(tasks[i], ready));
                    await site.VerifyWorkerCheckAsync(log, tasks[i], true, bobId);
                    Assert.Contains("WaitingForTask", await FetchAsync(page, runs[i]));
                    job = [ready];
                }
                if (stage is "Waiting" or "Resume" or "Retry")
                {
                    await site.RevokeManualGrantAsync(editor, version, "qa");
                    await site.WorkerAsync("probe:retry", job);
                }
                else if (stage == "Delivery")
                {
                    await site.WorkerAsync("probe:deliver", job);
                    await site.RevokeManualGrantAsync(editor, version, "qa");
                }
                else await site.RevokeDuringWorkerAsync(stage, tasks[i], editor, version);
                await site.VerifyWorkerCheckAsync(log, tasks[i], stage == "Delivery", bobId);
                foreach (var path in new[] { runs[i], runs[i] + "/events" })
                {
                    CheckScope(await FetchAsync(page, path, 403), true);
                    CheckScope(await site.CheckedDirectAsync(path, 403), true);
                }
                await site.RestoreManualGrantAsync(editor, "qa");
            }
            Assert.Equal(reranks + (stage is "Model" or "Publish" or "Delivery" ? 1 : 0), site.RerankCalls.Length);
            Assert.Equal(calls + (stage is "Publish" or "Delivery" ? 1 : 0), site.ModelCalls.Length);
            var persisted = await FetchAsync(page, runs[i]);
            CheckScope(persisted);
            if (stage == "Delivery") Assert.Contains("75℃", persisted);
            else
            {
                var failed = JsonSerializer.Deserialize<JsonElement>(persisted);
                Assert.Equal("Failed", failed.GetProperty("state").GetString());
                Assert.Equal("revoked", failed.GetProperty("reason").GetString());
                Assert.Empty(failed.GetProperty("segments").EnumerateArray());
            }
        }
        Assert.Equal(reads, site.WorkerReads);
        Assert.Empty((await site.WorkerAsync("pending")).EnumerateArray());
        Assert.All((await site.WorkerAsync("wake", tasks)).EnumerateArray(), row => Assert.False(row.GetBoolean()));
        Assert.Equal(reads, site.WorkerReads);
        Assert.Equal(5, site.RerankCalls.Length);
        Assert.Equal(4, site.ModelCalls.Length);
        foreach (var value in site.RerankCalls.Skip(1).Concat(site.ModelCalls.Skip(1)))
        {
            Assert.Contains("75℃", value);
            CheckScope(value);
        }
    }
}
