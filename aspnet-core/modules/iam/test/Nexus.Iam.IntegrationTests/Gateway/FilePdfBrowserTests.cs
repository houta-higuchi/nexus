using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FilePdfBrowserTests
{
    public FilePdfBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Pdf_answer_survives_publication_and_restart_and_only_previews_the_authorized_page()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartPdfAsync();
        await using var context = await site.NewContextAsync();
        var (page, run, _) = await site.AskWaitingAsync(context, "bob", label: "sample.pdf · V3");
        await site.WorkerAsync("reconcile");
        var answer = await page.EvaluateAsync<string>("async path => (await fetch(path)).text()", run);
        Assert.Contains("75℃", answer);
        Assert.DoesNotContain("85℃", answer);
        Assert.DoesNotContain("iVBOR", answer);
        Assert.DoesNotContain("%PDF", answer);
        Assert.DoesNotContain("E002", Assert.Single(site.ModelCalls));
        await page.ReloadAsync();
        var button = page.GetByRole(AriaRole.Button, new() { Name = "sample.pdf · V3 · 第 32 页" }).First;
        await button.WaitForAsync();
        var panel = page.GetByRole(AriaRole.Dialog, new() { Name = "原文预览" });
        var original = await OpenPageAsync(page, site);
        var bytes = await original.BodyAsync();
        await site.PublishNextAsync();
        await site.RestartAssistantAsync();
        await page.ReloadAsync();
        var restored = await OpenPageAsync(page, site);
        Assert.Equal(original.Url, restored.Url);
        Assert.Equal(bytes, await restored.BodyAsync());
        var path = new Uri(restored.Url).AbsolutePath;
        Assert.StartsWith(run + "/evidence/", path);
        var citation = path[..^8];
        await site.VerifyPageAuditAsync("DelegatedCallAllowed");
        Assert.Equal(200, await site.DirectAsync(path));
        async Task DeniedAsync(IPage client, string url, int? expected = null)
        {
            var reply = await client.EvaluateAsync<JsonElement>("""
                async path => {
                    const r = await fetch(path);
                    return {status:r.status, body:await r.text(), type:r.headers.get('content-type')};
                }
                """, url);
            var status = reply.GetProperty("status").GetInt32();
            if (expected.HasValue) Assert.Equal(expected.Value, status);
            else Assert.Contains(status, new[] { 400, 401, 403, 404 });
            Assert.NotEqual("image/png", reply.GetProperty("type").GetString());
            var body = reply.GetProperty("body").GetString()!;
            if (body.Length != 0)
                Assert.All(JsonSerializer.Deserialize<JsonElement>(body).EnumerateObject(),
                    field => Assert.Contains(field.Name, new[] { "code", "correlationId" }));
        }
        foreach (var url in new[] { path + "?page=1", citation + "?versionId=" + Guid.NewGuid(),
            run + "/evidence/ev_" + Guid.NewGuid() + "/preview", path + "?conversationId=" + Guid.NewGuid() })
            await DeniedAsync(page, url);
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        await DeniedAsync(alice, citation);
        await DeniedAsync(alice, path);
        foreach (var (fault, status) in new[]
        {
            ("version", 401), ("""{"page":31}""", 401), ("""{"page":0}""", 400), ("""{"page":1,"page":32}""", 400)
        })
        {
            site.PreviewFault = fault;
            // Invalid arguments injected at the File boundary are a dependency failure to the Assistant.
            await DeniedAsync(page, path, status == 400 ? 503 : 403);
            Assert.Equal(status, site.PreviewStatus);
        }
        await site.RevokePreviewAsync();
        await button.ClickAsync();
        await panel.GetByText("无法预览原文").WaitForAsync();
        Assert.Equal(0, await panel.Locator("img").CountAsync());
        await DeniedAsync(page, path);
        Assert.Equal(403, await site.DirectAsync(path));
        await site.VerifyPageAuditAsync("DelegatedCallDenied");
        var metadata = await page.EvaluateAsync<string>("async path => (await fetch(path)).text()", citation);
        Assert.DoesNotContain("iVBOR", metadata);
        Assert.DoesNotContain("%PDF", metadata);
        Assert.DoesNotContain("75℃", metadata);
        var evidence = JsonSerializer.Deserialize<JsonElement>(metadata);
        Assert.Equal(32, evidence.GetProperty("locator").GetProperty("page").GetInt32());
        Assert.Equal(new[] { "evidenceId", "locator", "source" }, evidence.EnumerateObject().Select(field => field.Name).Order());
        Assert.Equal(1, site.OriginalReads);
        await panel.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync();
        await site.RevokePreviewEntryAsync();
        var arrivals = site.Count(path);
        await DeniedAsync(page, path);
        Assert.Equal(arrivals, site.Count(path));
        await page.ReloadAsync();
        await page.GetByText("sample.pdf · V3 · 第 32 页").First.WaitForAsync();
        Assert.Equal(0, await button.CountAsync());
        Assert.Contains("75℃", await page.Locator("body").InnerTextAsync());
        await CoverageAsync(site, page, citation);
    }

    internal static async Task<IResponse> OpenPageAsync(IPage page, AiBrowserFixture site)
    {
        var button = page.GetByRole(AriaRole.Button, new() { Name = "sample.pdf · V3 · 第 32 页" }).First;
        var panel = page.GetByRole(AriaRole.Dialog, new() { Name = "原文预览" });
        var response = await page.RunAndWaitForResponseAsync(() => button.ClickAsync(),
            r => r.Url.EndsWith("/preview", StringComparison.Ordinal));
        Assert.True(response.Status == 200, $"Assistant {response.Status} File {site.PreviewStatus}");
        Assert.Equal("image/png", response.Headers["content-type"]);
        Assert.Contains("no-store", response.Headers["cache-control"]);
        Assert.False(response.Headers.ContainsKey("content-disposition"));
        var image = panel.Locator("img");
        await image.WaitForAsync();
        Assert.True(await panel.EvaluateAsync<bool>("""
            async panel => {
              const img = panel.querySelector('img');
              await img.decode();
              const area = panel.querySelector('[aria-label="引用区域"]').getBoundingClientRect();
              const box = img.getBoundingClientRect();
              const contains = y => area.top < box.top + box.height * y && area.bottom > box.top + box.height * y;
              return img.naturalWidth === 960 && img.naturalHeight === 640 &&
                contains(142/320) && !contains(83/320) && area.left < box.left + box.width * 0.1 &&
                area.right > box.left + box.width * 0.4 && area.right < box.left + box.width * 0.7;
            }
            """));
        await panel.GetByRole(AriaRole.Button, new() { Name = "关闭" }).ClickAsync();
        return response;
    }

    private static async Task CoverageAsync(AiBrowserFixture site, IPage page, string original)
    {
        var input = page.GetByLabel("输入问题");
        async Task<string> AskAsync(string text)
        {
            await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).WaitForAsync();
            await input.FillAsync(text);
            var response = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
                r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
            Assert.Equal(202, response.Status);
            return "/api/ai/file-qa/runs/" + (await response.JsonAsync())!.Value.GetProperty("runId").GetString();
        }
        await page.GotoAsync(site.FileHome + "#/file-qa");
        foreach (var label in new[] { "photo.pdf", "partial.pdf", "drawing.pdf" })
            await page.Locator("article").Filter(new() { HasText = label })
                .GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
        await page.GetByRole(AriaRole.Region, new() { Name = "已选资料" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var run = await AskAsync("E001 上限？");
        await site.WorkerAsync("reconcile");
        await page.ReloadAsync();
        await page.GetByText("第 33 页的扫描页或纯图片未分析", new() { Exact = false }).First.WaitForAsync();
        var body = await page.Locator("body").InnerTextAsync();
        Assert.Contains("第 32 页的图片或图纸未分析", body);
        Assert.Contains("75℃", body);
        Assert.DoesNotContain("95℃", body);
        var mixed = run + original[original.IndexOf("/evidence/", StringComparison.Ordinal)..];
        Assert.Equal(404, await page.EvaluateAsync<int>("async path => (await fetch(path)).status", mixed));
        var calls = site.ModelCalls.Length;
        await AskAsync("图纸上 E001 上限开关如何接线？");
        await page.GetByText("仅凭现有文字无法判断", new() { Exact = false }).First.WaitForAsync();
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "scan.pdf" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        await AskAsync("E001 上限？");
        await site.WorkerAsync("reconcile");
        await page.ReloadAsync();
        await page.GetByText("纯扫描 PDF 无法分析", new() { Exact = false }).First.WaitForAsync();
        Assert.Equal(calls, site.ModelCalls.Length);
        Assert.DoesNotContain("95℃", site.ModelInput);
    }
}
