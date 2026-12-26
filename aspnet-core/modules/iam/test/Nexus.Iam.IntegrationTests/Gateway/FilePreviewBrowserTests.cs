using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FilePreviewBrowserTests
{
    public FilePreviewBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Citations_show_only_the_authorized_original_lines_and_recheck_preview_independently()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartPreviewAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        await page.GotoAsync(site.FileHome + "#/file-qa");
        foreach (var title in new[] { "sample.txt · V3", "pump.md · V1" })
            await page.Locator("article").Filter(new() { HasText = title })
                .GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "已选资料" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var input = page.GetByLabel("输入问题");
        await input.FillAsync("E001 上限是多少？");
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        var txt = page.GetByRole(AriaRole.Button, new() { Name = "sample.txt · V3 · 第 4 行" }).First;
        var md = page.GetByRole(AriaRole.Button, new() { Name = "pump.md · V1 · 第 5～7 行" }).First;
        await txt.WaitForAsync();
        await md.WaitForAsync();
        var originals = site.OriginalReads;
        Assert.Equal(2, originals);
        await site.PublishNextAsync();
        var panel = page.GetByRole(AriaRole.Dialog, new() { Name = "原文预览" });
        var first = await page.RunAndWaitForResponseAsync(() => txt.ClickAsync(),
            r => r.Url.EndsWith("/preview", StringComparison.Ordinal));
        Assert.True(first.Status == 200 && site.PreviewStatus == 200,
            $"TXT preview Assistant {first.Status} File {site.PreviewStatus}");
        await panel.GetByText("E001 上限为 75℃。").WaitForAsync();
        Assert.DoesNotContain("85℃", await panel.InnerTextAsync());
        await panel.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync();
        var response = await page.RunAndWaitForResponseAsync(() => md.ClickAsync(),
            r => r.Url.EndsWith("/preview", StringComparison.Ordinal));
        Assert.True(response.Status == 200 && site.PreviewStatus == 200,
            $"Markdown preview Assistant {response.Status} File {site.PreviewStatus}");
        var path = new Uri(response.Url).AbsolutePath;
        Assert.StartsWith(run + "/evidence/", path);
        await panel.GetByText("## 泵组").WaitForAsync();
        Assert.Contains("73℃", await panel.Locator("mark").InnerTextAsync());
        Assert.Equal(3, await panel.Locator("li").CountAsync());
        await panel.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync();
        async Task<JsonElement> ReadAsync(string url) => await page.EvaluateAsync<JsonElement>("""
            async path => {
                const response = await fetch(path);
                return {status:response.status,body:await response.text()};
            }
            """, url);
        var data = JsonSerializer.Deserialize<JsonElement>((await ReadAsync(path)).GetProperty("body").GetString()!);
        Assert.Equal(2, data.EnumerateObject().Count());
        Assert.Equal(5, data.GetProperty("first").GetInt32());
        Assert.Equal(new[] { "## 泵组", "", "E001 上限为 73℃。" }, data.GetProperty("lines").Deserialize<string[]>());
        Assert.Equal(200, await site.DirectAsync(path));
        await site.VerifyLineAuditAsync("DelegatedCallAllowed");
        var evidence = path[..^8];
        foreach (var invalid in new[] { path + "?first=1", path + "?versionId=" + Guid.NewGuid(), evidence + "/download" })
        {
            var bad = await ReadAsync(invalid);
            Assert.Contains(bad.GetProperty("status").GetInt32(), new[] { 400, 403, 404 });
            Assert.DoesNotContain("泵组", bad.GetProperty("body").GetString());
        }
        foreach (var (fault, expected) in new[]
        {
            ("missing", 404), ("version", 401), ("{\"first\":1,\"last\":7}", 401), ("{\"first\":1,\"last\":101}", 400),
            ("{\"first\":5,\"first\":5,\"last\":7}", 400)
        })
        {
            site.PreviewFault = fault;
            var denied = await ReadAsync(path);
            Assert.Equal(expected, site.PreviewStatus);
            Assert.NotEqual(200, denied.GetProperty("status").GetInt32());
            Assert.DoesNotContain("泵组", denied.GetProperty("body").GetString());
        }
        await site.RevokePreviewAsync();
        await md.ClickAsync();
        await panel.GetByText("无法预览原文").WaitForAsync();
        Assert.DoesNotContain("泵组", await page.Locator("body").InnerTextAsync());
        foreach (var result in new[] { await site.CheckedDirectAsync(path, 403),
            await FileHistoryRequests.FetchAsync(page, path, 403) })
        {
            Assert.DoesNotContain("73℃", result);
            Assert.DoesNotContain("泵组", result);
            Assert.DoesNotContain("pump.md", result);
        }
        Assert.Equal(200, (await ReadAsync(evidence)).GetProperty("status").GetInt32());
        Assert.Contains("73℃", (await ReadAsync(run)).GetProperty("body").GetString());
        await site.VerifyLineAuditAsync("DelegatedCallDenied");
        await site.RevokePreviewEntryAsync();
        var arrivals = site.Count(path);
        Assert.Equal(403, (await ReadAsync(path)).GetProperty("status").GetInt32());
        Assert.Equal(arrivals, site.Count(path));
        Assert.Equal(originals, site.OriginalReads);
    }
}
