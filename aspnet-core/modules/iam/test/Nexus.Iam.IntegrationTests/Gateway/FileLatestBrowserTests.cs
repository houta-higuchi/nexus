using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileLatestBrowserTests
{
    public FileLatestBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Latest_opens_a_separate_version_and_preserves_the_original()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartWaitAsync();
        await using var browser = await site.NewContextAsync();
        var (page, originalRun, _) = await site.AskWaitingAsync(browser, "bob");
        var original = page.Url;
        await site.WorkerAsync("reconcile");
        Assert.Contains("75℃", await ReadAsync(page, originalRun));
        await site.PublishNextAsync();
        var latest = page.GetByRole(AriaRole.Button, new() { Name = "另询最新版本" });
        Assert.True(await latest.IsVisibleAsync(), "有权限的用户可以从原会话另询最新版本");
        var response = await page.RunAndWaitForResponseAsync(() => latest.ClickAsync(),
            r => r.Url.EndsWith("/latest", StringComparison.Ordinal));
        Assert.Equal(200, response.Status);
        await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).GetByText("sample.txt · V4").WaitForAsync();
        Assert.NotEqual(original, page.Url);
        var latestUrl = page.Url;
        var (run, ask) = await AskAsync(page);
        var originalPath = new Uri(response.Url).AbsolutePath;
        var conversation = new Uri(ask.Url).AbsolutePath[..^"/messages".Length];
        var latestBody = response.Request.PostData!;
        var command = JsonSerializer.Deserialize<JsonElement>(latestBody);
        Assert.Equal(200, await site.DirectPostAsync(originalPath, command));
        Assert.Equal(404, await site.DirectPostAsync(originalPath, new { fileId = Guid.NewGuid(), requestId = Guid.NewGuid() }));
        Assert.Equal(400, await site.DirectPostAsync(originalPath, new
        {
            fileId = command.GetProperty("fileId"), requestId = Guid.NewGuid(), versionId = Guid.NewGuid()
        }));
        var stale = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var result = await FetchAsync(page, new Uri(ask.Url).AbsolutePath, ask.Request.PostData!);
            Assert.Equal(202, result.GetProperty("status").GetInt32());
            stale.Add("/api/ai/file-qa/runs/" + result.GetProperty("body").GetProperty("runId").GetString());
        }
        var pending = (await site.WorkerAsync("pending")).EnumerateArray().ToArray();
        Assert.Equal(4, pending.Length);
        // 断开浏览器订阅，只让第一条答复真正送达。保留另一条已生成、未交付的回答。
        await page.GotoAsync(await page.EvaluateAsync<string>("() => document.querySelector('link[rel=stylesheet]').href"));
        await site.WorkerAsync("wake", new[] { pending[0] });
        var answer = await ReadAsync(page, run);
        Assert.Contains("65℃", answer);
        Assert.DoesNotContain("75℃", answer);
        Assert.Equal(2, site.WorkerReads.Length);
        Assert.Equal(2, site.ModelCalls.Length);
        Assert.Contains("65℃", site.ModelCalls.Last());
        await site.WorkerAsync("wake", new[] { pending[1] });
        Assert.Equal(3, site.ModelCalls.Length);
        Assert.Contains("65℃", site.ModelCalls.Last());
        // 从 File Admin 另开固定 V4，V5 发布后再提问。
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "sample.txt · V4" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        await page.GetByLabel("输入问题").WaitForAsync();
        var fifth = await site.PublishDuringModelCheckAsync(pending[2]);
        await site.WorkerAsync("wake", new[] { pending[3] });
        Assert.Empty((await site.WorkerAsync("pending")).EnumerateArray());
        Assert.Equal(3, site.ModelCalls.Length);
        Assert.Equal(2, site.WorkerReads.Length);
        Assert.Equal(2, site.ExecutionSteps.Count(step => step == "check 404"));
        Assert.DoesNotContain(site.WorkerReads, read => read.Contains(fifth.ToString(), StringComparison.Ordinal));
        foreach (var path in stale.Append(conversation).Append(stale[0] + "/events"))
            await RefusedAsync(page, path, 409, "Recheck");
        Assert.Contains("65℃", await ReadAsync(page, run));
        var fixedAnswer = await AskAsync(page, false);
        // An independent snapshot and replay may race with the normal UI subscription.
        var reads = await Task.WhenAll(ReadAsync(page, fixedAnswer.Run), ReadAsync(page, fixedAnswer.Run + "/events"));
        Assert.All(reads, value => Assert.Contains("65℃", value));
        await page.GetByText("sample.txt · V4 · 第 4 行", new() { Exact = false }).WaitForAsync();
        Assert.Contains("65℃", await page.Locator("body").InnerTextAsync());
        Assert.Equal(4, site.ModelCalls.Length);
        Assert.DoesNotContain(site.ModelCalls, input => input.Contains("55℃", StringComparison.Ordinal));
        await page.GotoAsync(latestUrl);
        await page.GetByText("资料版本已变化，请重新查询。").WaitForAsync();
        Assert.DoesNotContain("55℃", await page.Locator("body").InnerTextAsync());
        site.LaunchFault = "unconfirmed";
        await RefusedAsync(page, originalPath, 503, "Unavailable", latestBody);
        await RefusedAsync(page, stale[0], 503, "Unavailable");
        site.LaunchFault = null;
        await site.DenyCurrentAsync();
        await RefusedAsync(page, originalPath, 404, "NotFound", latestBody);
        foreach (var path in new[] { conversation, stale[0], stale[0] + "/events" })
            await RefusedAsync(page, path, 404, "NotFound");
        await page.ReloadAsync();
        await page.GetByRole(AriaRole.Alert).Filter(new() { HasText = "重新选择" }).WaitForAsync();
        var denied = await page.Locator("body").InnerTextAsync();
        foreach (var marker in new[] { "V5", "55℃", "65℃", "sample.txt", fifth.ToString() })
            Assert.DoesNotContain(marker, denied);
        await page.GotoAsync(original);
        await page.GetByText("sample.txt · V3 · 第 4 行", new() { Exact = false }).WaitForAsync();
        Assert.DoesNotContain("65℃", await page.Locator("body").InnerTextAsync());
        await site.DenyLatestAsync();
        var arrivals = site.Count(originalPath);
        Assert.Equal(403, await page.EvaluateAsync<int>("""
            async ([path,body]) => (await fetch(path, {method:'POST', headers:{
                'Content-Type':'application/json','X-Nexus-CSRF':'1'
            },body})).status
            """, new[] { originalPath, latestBody }));
        Assert.Equal(arrivals, site.Count(originalPath));
        Assert.Equal(403, await site.DirectPostAsync(originalPath, command));
        await site.AssertDenialsAsync();
    }

    private static async Task<JsonElement> FetchAsync(IPage page, string path, string? body = null) =>
        JsonSerializer.Deserialize<JsonElement>(await page.EvaluateAsync<string>("""
            async ([path,body]) => {
                const response = await fetch(path, body ? {
                    method:'POST', headers:{'X-Nexus-CSRF':'1','Content-Type':'application/json'},
                    body: JSON.stringify({...JSON.parse(body), requestId:crypto.randomUUID()})
                } : {});
                return JSON.stringify({status:response.status, body:await response.json()});
            }
            """, new[] { path, body }));

    private static async Task RefusedAsync(IPage page, string path, int status, string code, string? body = null)
    {
        var result = await FetchAsync(page, path, body);
        Assert.Equal(status, result.GetProperty("status").GetInt32());
        var failure = result.GetProperty("body");
        Assert.Equal(code, failure.GetProperty("code").GetString());
        Assert.False(string.IsNullOrEmpty(failure.GetProperty("correlationId").GetString()));
        Assert.Equal(["code", "correlationId"], failure.EnumerateObject().Select(p => p.Name).Order().ToArray());
    }

    private static async Task<(string Run, IResponse Response)> AskAsync(IPage page, bool waiting = true)
    {
        var input = page.GetByLabel("输入问题");
        await input.FillAsync("E001 上限");
        var response = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, response.Status);
        if (waiting) await page.GetByRole(AriaRole.Article).GetByText("正在解析资料，可关闭页面").WaitForAsync();
        return ("/api/ai/file-qa/runs/" + (await response.JsonAsync())!.Value.GetProperty("runId").GetString(), response);
    }

    private static Task<string> ReadAsync(IPage page, string path) => page.EvaluateAsync<string>(
        "async path => {const r = await fetch(path); if(!r.ok) throw Error(r.status);return r.text()}", path);
}
