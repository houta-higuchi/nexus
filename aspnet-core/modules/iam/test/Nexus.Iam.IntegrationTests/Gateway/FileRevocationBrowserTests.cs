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
        await using var browser = await site.NewContextAsync();
        var (page, run, body) = await site.AskWaitingAsync(browser, "bob");
        var conversation = "/api/ai/file-qa/conversations/" +
            Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(page.Url).Query)["fileConversation"].Single();
        await page.GotoAsync(await page.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        await using var admin = await site.NewContextAsync();
        var editor = await site.GrantEditorAsync(admin);
        var metadata = JsonSerializer.Deserialize<JsonElement>(await FetchAsync(page, conversation));
        var version = metadata.GetProperty("launchFiles")[0].GetProperty("versionId").GetGuid();
        var command = JsonNode.Parse(body)!;
        var runs = new List<string> { run };
        var stages = new[] { "Waiting", "Retry", "Tool", "Rerank", "Model", "Publish", "RerankFeature", "Delivery" };
        foreach (var _ in stages)
        {
            command["requestId"] = Guid.NewGuid();
            var reply = await FetchAsync(page, conversation + "/messages", 202, command: command.ToJsonString());
            runs.Add("/api/ai/file-qa/runs/" + JsonSerializer.Deserialize<JsonElement>(reply).GetProperty("runId").GetGuid());
        }
        var tasks = (await site.WorkerAsync("pending")).EnumerateArray().ToArray();
        Assert.Equal(runs.Count, tasks.Length);
        await site.WorkerAsync("probe:allowed", new[] { tasks[0] });
        Assert.Contains("75℃", await FetchAsync(page, run));
        var request = Assert.Single(site.RerankCalls);
        Assert.Contains("75℃", request);
        Assert.DoesNotContain("85℃", request);
        Assert.Contains("75℃", Assert.Single(site.ModelCalls));
        await site.VerifyWorkerContentAsync(log, tasks[0]);
        await site.VerifyWorkerCheckAsync(log, tasks[0], true);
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
                if (stage is "Waiting" or "Retry")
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
                await site.VerifyWorkerCheckAsync(log, tasks[i], stage == "Delivery");
                foreach (var path in new[] { runs[i], runs[i] + "/events" })
                {
                    Assert.DoesNotContain("75℃", await FetchAsync(page, path, 403));
                    Assert.DoesNotContain("75℃", await site.CheckedDirectAsync(path, 403));
                }
                await site.RestoreManualGrantAsync(editor, "qa");
            }
            Assert.Equal(reranks + (stage is "Model" or "Publish" or "Delivery" ? 1 : 0), site.RerankCalls.Length);
            Assert.Equal(calls + (stage is "Publish" or "Delivery" ? 1 : 0), site.ModelCalls.Length);
            var persisted = await FetchAsync(page, runs[i]);
            if (stage == "Delivery") Assert.Contains("75℃", persisted);
            else
            {
                var failed = JsonSerializer.Deserialize<JsonElement>(persisted);
                Assert.Equal("Failed", failed.GetProperty("state").GetString());
                Assert.Equal("revoked", failed.GetProperty("reason").GetString());
                Assert.Empty(failed.GetProperty("segments").EnumerateArray());
            }
        }
        Assert.Single(site.WorkerReads);
        Assert.Empty((await site.WorkerAsync("pending")).EnumerateArray());
        Assert.All((await site.WorkerAsync("wake", tasks)).EnumerateArray(), row => Assert.False(row.GetBoolean()));
        Assert.Single(site.WorkerReads);
        Assert.Equal(4, site.RerankCalls.Length);
        Assert.Equal(3, site.ModelCalls.Length);
    }
}
