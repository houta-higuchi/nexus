using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileWaitBrowserTests
{
    public FileWaitBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Cancelling_one_waiter_does_not_cancel_peer()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartWaitAsync(corruptNext: true, enableLinePreview: true);
        await using var first = await site.NewContextAsync();
        await using var other = await site.NewContextAsync();
        var (alice, cancelled, body) = await site.AskWaitingAsync(first, "alice");
        var (bob, run, request) = await site.AskWaitingAsync(other, "bob");
        var scope = JsonSerializer.Deserialize<JsonElement>(request).GetProperty("scope");
        var selected = Assert.Single(scope.GetProperty("files").EnumerateArray());
        var queued = (await site.WorkerAsync("pending")).EnumerateArray().ToArray();
        Assert.Equal(2, queued.Length);
        Assert.All(queued, item => Assert.Equal("taskId", Assert.Single(item.EnumerateObject()).Name));
        Assert.Empty(site.ModelCalls);
        Assert.Empty(site.WorkerReads);
        var cancel = await alice.RunAndWaitForResponseAsync(
            () => alice.GetByRole(AriaRole.Button, new() { Name = "停止任务" }).ClickAsync(),
            r => r.Url.EndsWith(cancelled + "/commands", StringComparison.Ordinal));
        Assert.Equal(202, cancel.Status);
        Assert.Equal(202, await site.DirectPostAsync(cancelled + "/commands", JsonSerializer.Deserialize<JsonElement>(cancel.Request.PostData!)));
        Assert.Equal(400, await site.DirectPostAsync(cancelled + "/commands", new { requestId = Guid.NewGuid(), action = "cancel", text = "伪造" }));
        await alice.GetByRole(AriaRole.Article).GetByText("任务已停止").WaitForAsync();
        Assert.Contains("Cancelled", await ReadAsync(alice, cancelled));
        Assert.Contains("WaitingForTask", await ReadAsync(bob, run));
        var original = bob.Url;
        // 导航到同源静态资源，断开订阅并保留原浏览器的认证环境。
        await bob.GotoAsync(await bob.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        // 登录会话结束不应重启或取消已经正式提交的任务。
        Assert.Equal(200, await bob.EvaluateAsync<int>(
            "async () => (await fetch('/bff/logout',{method:'POST',headers:{'X-Nexus-CSRF':'1'}})).status"));
        var submitted = Assert.Single((await site.WorkerAsync("pending")).EnumerateArray());
        async Task<string> AdditionalAsync()
        {
            var path = "/api/ai/file-qa/conversations/" + Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(alice.Url).Query)["fileConversation"].Single() + "/messages";
            return await alice.EvaluateAsync<string>("""
                async ([path,body]) => {
                    const request = JSON.parse(body);
                    request.requestId = crypto.randomUUID();
                    const response = await fetch(path, {method:'POST',headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                        body:JSON.stringify(request)});
                    if (!response.ok) throw Error(response.status);
                    return '/api/ai/file-qa/runs/' + (await response.json()).runId;
                }
                """, new[] { path, body });
        }
        async Task<JsonElement> NewTaskAsync() => Assert.Single(
            (await site.WorkerAsync("pending")).EnumerateArray(), item => !JsonElement.DeepEquals(item, submitted));

        var revoked = await AdditionalAsync();
        var before = await NewTaskAsync();
        await site.AllowAnswerTaskAsync(false);
        await site.WorkerAsync("wake", new[] { before });
        Assert.Contains("revoked", await ReadAsync(alice, revoked));
        await site.AllowAnswerTaskAsync(true);
        await AdditionalAsync();
        var after = await NewTaskAsync();
        await site.DisableAliceAsync();
        await site.WorkerAsync("wake", new[] { after });
        Assert.Empty(site.ModelCalls);
        Assert.Empty(site.WorkerReads);
        await site.PublishNextAsync();
        var resumed = await site.WorkerAsync("wake", new[] { queued[0], queued[1], submitted });
        Assert.Single(resumed.EnumerateArray(), value => value.GetBoolean());
        Assert.Equal(401, await bob.EvaluateAsync<int>("async path => (await fetch(path)).status", run));
        await using var fresh = await site.NewContextAsync();
        bob = await site.LoginAsync(fresh, "bob");
        await bob.GotoAsync(original);
        var answer = await ReadAsync(bob, run);
        Assert.True(answer.Contains("Completed", StringComparison.Ordinal), answer + " " + string.Join(" ", site.ExecutionSteps));
        var steps = site.ExecutionSteps;
        var issued = steps.Count(step => step == "file-qa-delegations 200");
        Assert.True(issued > 0);
        Assert.Equal(2 * issued, steps.Count(step => step == "machine 200"));
        Assert.Equal(2 * issued, steps.Count(step => step == "verify 204"));
        Assert.Contains("75℃", answer);
        Assert.DoesNotContain("65℃", answer);
        await VerifyOriginalLineAsync(bob, site, run, answer, selected);
        var frames = await ReadAsync(bob, run + "/events");
        foreach (var fragment in new[] { "event: state", "event: answer", "event: terminal", "75℃" })
            Assert.Equal(2, frames.Split(fragment).Length);
        var replay = await bob.EvaluateAsync<string>(
            "async url => (await fetch(url, {headers:{'Last-Event-ID':'3'}})).text()", run + "/events");
        Assert.Empty(replay);
        Assert.Empty((await site.WorkerAsync("reconcile")).EnumerateArray());
        Assert.All((await site.WorkerAsync("wake", queued)).EnumerateArray(), value => Assert.False(value.GetBoolean()));
        Assert.Empty((await site.WorkerAsync("reconcile")).EnumerateArray());
        const string tasks = "/api/ai/file-qa/tasks";
        var notices = JsonSerializer.Deserialize<JsonElement>(await ReadAsync(bob, tasks));
        Assert.Equal(200, await site.DirectAsync(tasks));
        var notice = Assert.Single(notices.EnumerateArray());
        Assert.Equal(run.Split('/').Last(), notice.GetProperty("runId").GetString());
        Assert.True(notice.GetProperty("unread").GetBoolean());
        Assert.False(notice.TryGetProperty("createdAt", out _));
        var ack = tasks + "/" + run.Split('/').Last() + "/ack";
        for (var i = 0; i < 2; i++)
            Assert.Equal(204, await bob.EvaluateAsync<int>(
                "async url => (await fetch(url,{method:'POST',headers:{'X-Nexus-CSRF':'1'}})).status", ack));
        Assert.False(JsonSerializer.Deserialize<JsonElement>(await ReadAsync(bob, tasks))[0].GetProperty("unread").GetBoolean());
        Assert.Single(site.ModelCalls);
        Assert.Contains("75℃", site.ModelCalls[0]);
        Assert.DoesNotContain("65℃", site.ModelCalls[0]);
        var file = selected.GetProperty("fileId").GetGuid();
        var version = selected.GetProperty("versionId").GetGuid();
        Assert.Equal($"/internal/file/files/{file}/versions/{version}/qa/content 200", Assert.Single(site.WorkerReads));
        var input = bob.GetByLabel("输入问题");
        await input.FillAsync("事故原因是什么？");
        await input.PressAsync("Enter");
        await bob.GetByText("证据不足", new() { Exact = false }).First.WaitForAsync();
        Assert.Single(site.ModelCalls);
        Assert.Single(site.WorkerReads);
        await bob.GotoAsync(site.FileHome + "#/file-qa");
        await bob.Locator("article").Filter(new() { HasText = "sample.txt · V4" }).Locator("button.ant-btn-primary").ClickAsync();
        await bob.WaitForURLAsync(site.Home + "?fileConversation=*");
        await input.FillAsync("E001 上限");
        await input.PressAsync("Enter");
        await bob.GetByRole(AriaRole.Article).GetByText("正在解析资料，可关闭页面").WaitForAsync();
        // 没有投递完成通知，只扫描登记过的等待任务。
        var repaired = await site.WorkerAsync("reconcile");
        Assert.True(Assert.Single(repaired.EnumerateArray()).GetBoolean());
        await bob.GetByRole(AriaRole.Article).GetByText("资料处理失败", new() { Exact = false }).WaitForAsync();
        Assert.Single(site.ModelCalls);
        Assert.Equal(2, site.WorkerReads.Length);
        await site.RevokeTaskSortAsync();
        Assert.Equal(403, await bob.EvaluateAsync<int>("async path => (await fetch(path)).status", tasks));
        Assert.Equal(403, await site.DirectAsync(tasks));
        await site.RevokeLaunchAsync();
        var denial = await bob.EvaluateAsync<int>("async path => (await fetch(path)).status", run);
        Assert.Equal(403, denial);
    }

    private static async Task VerifyOriginalLineAsync(IPage page, AiBrowserFixture site, string run, string answer, JsonElement selected)
    {
        var segment = Assert.Single(JsonSerializer.Deserialize<JsonElement>(answer).GetProperty("segments").EnumerateArray());
        var evidence = Assert.Single(segment.GetProperty("evidenceIds").EnumerateArray()).GetString();
        var receipt = Assert.Single(site.WorkerModelReceipts);
        Assert.Equal(evidence, Assert.Single(receipt.GetProperty("evidenceIds").EnumerateArray()).GetString());
        var citation = run + "/evidence/" + evidence;
        var details = JsonSerializer.Deserialize<JsonElement>(await ReadAsync(page, citation));
        Assert.True(JsonElement.DeepEquals(selected, details.GetProperty("source")));

        const string label = "sample.txt · V3 · 第 4 行";
        await page.GetByText(label, new() { Exact = true }).First.WaitForAsync();
        var button = page.GetByRole(AriaRole.Button, new() { Name = label, Exact = true });
        Assert.True(await button.IsVisibleAsync(), "等待完成后应能点击原版引用");
        var preview = await page.RunAndWaitForResponseAsync(() => button.ClickAsync(),
            response => response.Url.EndsWith("/preview", StringComparison.Ordinal));
        Assert.Equal(citation + "/preview", new Uri(preview.Url).AbsolutePath);
        Assert.Equal(200, preview.Status);
        Assert.Equal(200, site.PreviewStatus);
        var panel = page.GetByRole(AriaRole.Dialog, new() { Name = "原文预览" });
        Assert.Equal("E001 上限为 75℃。", await panel.Locator("mark").InnerTextAsync());
        Assert.Equal("4", await panel.Locator("ol").GetAttributeAsync("start"));
        Assert.Equal(1, await panel.Locator("li").CountAsync());
        await panel.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync();
        await site.VerifyLineAuditAsync("DelegatedCallAllowed");
    }

    private static Task<string> ReadAsync(IPage page, string path) => page.EvaluateAsync<string>(
        "async path => {const r = await fetch(path); if(!r.ok) throw Error(r.status);return r.text()}", path);
}
