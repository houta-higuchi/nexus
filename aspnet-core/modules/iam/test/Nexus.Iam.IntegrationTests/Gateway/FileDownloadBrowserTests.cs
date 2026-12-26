using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileDownloadBrowserTests
{
    public FileDownloadBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Download_rechecks_the_original_version_and_independent_grants()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartDownloadAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        var list = await page.RunAndWaitForResponseAsync(
            () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
        var selectedFile = (await list.JsonAsync())!.Value.GetProperty("items")[0];
        var fileId = selectedFile.GetProperty("fileId").GetGuid();
        var version = selectedFile.GetProperty("versionId").GetGuid();
        var selected = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
        await selected.Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var input = page.GetByLabel("输入问题");
        await page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" }).WaitForAsync();
        Assert.True(await input.IsVisibleAsync(), "获准的文件问答应允许提问");
        await input.FillAsync("E001 的温度上限是多少？");
        var reply = await page.RunAndWaitForResponseAsync(() => input.PressAsync("Enter"),
            r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        var snapshot = await page.EvaluateAsync<JsonElement>("async path => (await fetch(path)).json()", run);
        var id = snapshot.GetProperty("segments")[0].GetProperty("evidenceIds")[0].GetString();
        var evidence = run + "/evidence/" + id;
        var download = evidence + "/download";
        async Task<JsonElement> ReadAsync(string url, IPage? browser = null) => await (browser ?? page).EvaluateAsync<JsonElement>("""
            async path => {
                const response = await fetch(path, {redirect:'manual', signal:AbortSignal.timeout(30000)});
                return {status:response.status, headers:Object.fromEntries(response.headers), body:await response.text()};
            }
            """, url);
        void Original(JsonElement result)
        {
            Assert.True(result.GetProperty("status").GetInt32() == 200,
                $"Assistant {result.GetProperty("status")}, File {site.DownloadStatus}");
            var headers = result.GetProperty("headers");
            Assert.Equal("application/octet-stream", headers.GetProperty("content-type").GetString());
            Assert.Contains("no-store", headers.GetProperty("cache-control").GetString());
            Assert.StartsWith("attachment", headers.GetProperty("content-disposition").GetString());
            Assert.Contains("sample.txt", headers.GetProperty("content-disposition").GetString());
            Assert.Equal("内部手册 3\r\nE002 上限为 85℃。\r\n\r\nE001 上限为 75℃。", result.GetProperty("body").GetString());
        }
        static void Denied(JsonElement result, params int[] statuses)
        {
            Assert.Contains(result.GetProperty("status").GetInt32(), statuses);
            var headers = result.GetProperty("headers");
            Assert.False(headers.TryGetProperty("location", out _));
            Assert.False(headers.TryGetProperty("content-disposition", out _));
            var body = result.GetProperty("body").GetString();
            Assert.DoesNotContain("://", body);
            if (!string.IsNullOrEmpty(body))
                Assert.All(JsonSerializer.Deserialize<JsonElement>(body).EnumerateObject(),
                    field => Assert.Contains(field.Name, new[] { "code", "correlationId" }));
            foreach (var secret in new[] { "sample.txt", "内部手册", "75℃", "application/octet-stream" })
                Assert.DoesNotContain(secret, result.GetRawText());
        }
        Original(await ReadAsync(download));
        await page.GetByRole(AriaRole.Button, new() { Name = "下载原件" }).First.WaitForAsync();
        await site.PublishNextAsync();
        var afterPublication = await ReadAsync(download);
        Original(afterPublication);
        Assert.Equal(afterPublication.GetProperty("body").GetString(), await site.DownloadDirectAsync(download));
        Assert.Equal($"/internal/file/files/{fileId}/versions/{version}/download", site.DownloadPath);
        await site.VerifyDownloadAuditAsync("DelegatedCallAllowed");
        foreach (var key in new[] { "fileId", "versionId" })
            Denied(await ReadAsync(download + "?" + key + "=" + Guid.NewGuid()), 400, 403);
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        Denied(await ReadAsync(download, alice), 404);
        foreach (var fault in new[] { "file", "version", "authorization" })
        {
            site.DownloadFault = fault;
            Denied(await ReadAsync(download), fault == "authorization" ? 503 : 403);
            Assert.Equal(fault == "authorization" ? 503 : 401, site.DownloadStatus);
        }
        site.DownloadFault = "revoke";
        Denied(await ReadAsync(download), 403);
        Assert.Equal(403, site.DownloadStatus);
        await site.VerifyDownloadAuditAsync("DelegatedCallDenied");
        Assert.DoesNotContain("sample.txt", await site.CheckedDirectAsync(download, 403));
        Assert.Equal(200, (await ReadAsync(evidence)).GetProperty("status").GetInt32());
        Denied(await ReadAsync(download), 403);
        await site.RestoreDownloadCallerAsync();
        Original(await ReadAsync(download));
        await site.RevokeDownloadGrantAsync(version);
        Denied(await ReadAsync(download), 403);
        Assert.Equal(404, site.DownloadStatus);
        Assert.DoesNotContain("sample.txt", await site.CheckedDirectAsync(download, 403));
        await using var fresh = await site.NewContextAsync();
        var bob = await site.LoginAsync(fresh, "bob");
        Denied(await ReadAsync(download, bob), 403);
        await site.RevokeDownloadEntryAsync();
        var arrivals = site.Count(download);
        Denied(await ReadAsync(download), 403);
        Assert.Equal(arrivals, site.Count(download));
        await page.ReloadAsync();
        await page.GetByText("sample.txt · V3 · 第 4 行").First.WaitForAsync();
        Assert.Equal(0, await page.GetByRole(AriaRole.Button, new() { Name = "下载原件" }).CountAsync());
        Assert.DoesNotContain("sample.txt", await site.CheckedDirectAsync(download, 403));
    }
}
