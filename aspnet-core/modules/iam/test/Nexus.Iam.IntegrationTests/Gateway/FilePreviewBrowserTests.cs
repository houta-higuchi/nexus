using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FilePreviewBrowserTests
{
    private const string Redeem = "/api/ai/file-qa/launches/redeem";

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
        await page.SetViewportSizeAsync(1366, 860);
        await page.GotoAsync(site.FileHome + "#/file-qa");
        var expectedTitles = new[] { "sample.txt · V3", "pump.md · V1" };
        foreach (var title in expectedTitles)
            await page.Locator("article").Filter(new() { HasText = title })
                .GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
        var selection = page.GetByRole(AriaRole.Region, new() { Name = "已选资料" });
        Assert.Equal(expectedTitles, await selection.Locator("li strong").AllTextContentsAsync());
        var navigation = page.WaitForRequestAsync(r => r.IsNavigationRequest && r.Url.StartsWith(site.Home, StringComparison.Ordinal));
        var redemption = page.WaitForResponseAsync(site.Home.TrimEnd('/') + Redeem);
        var launch = await page.RunAndWaitForResponseAsync(
            () => selection.Locator("button.ant-btn-primary").ClickAsync(), site.FileHome + "api/file/assistant-launches");
        Assert.Equal(200, launch.Status);
        var start = await navigation;
        var redeemed = await redemption;
        Assert.Equal(200, redeemed.Status);
        var conversationId = (await redeemed.JsonAsync())!.Value.GetProperty("conversationId").GetGuid();
        var launchId = JsonSerializer.Deserialize<JsonElement>(redeemed.Request.PostData!).GetProperty("launchId").GetGuid();
        Assert.True(start.Url == site.Home + "?launch=" + launchId, "跳转地址仅允许本次启动标识");
        Assert.False(start.Headers.ContainsKey("referer"));
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var scope = page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" });
        await scope.WaitForAsync();
        Assert.Equal(expectedTitles, await scope.Locator("span").AllTextContentsAsync());
        var input = page.GetByLabel("输入问题");
        await input.FillAsync("E001 上限是多少？");
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        var selected = JsonSerializer.Deserialize<JsonElement>(launch.Request.PostData!).GetProperty("items");
        var submitted = JsonSerializer.Deserialize<JsonElement>(reply.Request.PostData!).GetProperty("scope");
        Assert.Equal("selectedOnly", submitted.GetProperty("mode").GetString());
        var files = submitted.GetProperty("files");
        Assert.Equal(2, selected.GetArrayLength());
        Assert.Equal(2, files.GetArrayLength());
        for (var i = 0; i < 2; i++)
            foreach (var key in new[] { "fileId", "versionId" })
                Assert.Equal(selected[i].GetProperty(key).GetGuid(), files[i].GetProperty(key).GetGuid());
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        var txt = page.GetByRole(AriaRole.Button, new() { Name = "sample.txt · V3 · 第 4 行" }).First;
        var md = page.GetByRole(AriaRole.Button, new() { Name = "pump.md · V1 · 第 5～7 行" }).First;
        await txt.WaitForAsync();
        await md.WaitForAsync();
        var originals = site.OriginalReads;
        Assert.Equal(2, originals);
        await VerifyExpiredLaunchAsync(site, launchId, conversationId);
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

    private static async Task VerifyExpiredLaunchAsync(AiBrowserFixture site, Guid redeemed, Guid conversationId)
    {
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        await page.GotoAsync(site.FileHome + "#/file-qa");
        var row = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
        var issued = DateTimeOffset.UtcNow;
        await site.SetLaunchTimeAsync(issued);
        var endpoint = site.Home.TrimEnd('/') + Redeem;
        await page.RouteAsync(endpoint, async route =>
        {
            await site.SetLaunchTimeAsync(issued.AddMinutes(2));
            await route.ContinueAsync();
        });
        var reads = site.FileQaReads;
        Assert.True(reads > 0);
        var calls = site.ModelCalls;
        Assert.NotEmpty(calls);
        var requests = new List<string>();
        page.Request += (_, request) =>
        {
            if (request.Url.StartsWith(site.Home + "api/ai/", StringComparison.Ordinal))
                requests.Add(new Uri(request.Url).AbsolutePath);
        };
        var refused = await page.RunAndWaitForResponseAsync(
            () => row.Locator("button.ant-btn-primary").ClickAsync(), endpoint);
        Assert.Equal(409, refused.Status);
        var error = (await refused.JsonAsync())!.Value;
        Assert.Equal("Reselect", error.GetProperty("code").GetString());
        Assert.Equal(["code", "correlationId"], error.EnumerateObject().Select(field => field.Name).Order().ToArray());
        await page.GetByText("请返回 File Admin 重新选择").WaitForAsync();
        Assert.Equal(site.Home, page.Url);
        Assert.Empty(await page.GetByLabel("输入问题").AllAsync());
        Assert.Empty(await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).AllAsync());
        Assert.DoesNotContain("sample.txt", await page.Locator("body").InnerTextAsync());
        Assert.Equal(Redeem, Assert.Single(requests));

        // An already bound launch would return its original conversation even past the deadline.
        Task<string> RetryAsync(Guid launchId, int status) => FileHistoryRequests.FetchAsync(page, Redeem, status,
            command: JsonSerializer.Serialize(new { requestId = Guid.NewGuid(), launchId }));
        var expired = JsonSerializer.Deserialize<JsonElement>(refused.Request.PostData!).GetProperty("launchId").GetGuid();
        var retry = JsonSerializer.Deserialize<JsonElement>(await RetryAsync(expired, 409));
        Assert.Equal("Reselect", retry.GetProperty("code").GetString());
        Assert.False(retry.TryGetProperty("conversationId", out _));
        Assert.Equal(reads, site.FileQaReads);
        Assert.Equal(calls, site.ModelCalls);
        var original = JsonSerializer.Deserialize<JsonElement>(await RetryAsync(redeemed, 200));
        Assert.Equal(conversationId, original.GetProperty("conversationId").GetGuid());
    }
}
