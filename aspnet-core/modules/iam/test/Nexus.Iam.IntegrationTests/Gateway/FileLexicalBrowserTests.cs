using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileLexicalBrowserTests
{
    [AiBrowserFact]
    public async Task Only_matching_selected_entry_may_supply_a_neighbouring_clause()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartLexicalAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        var list = await page.RunAndWaitForResponseAsync(
            () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
        var item = Assert.Single((await list.JsonAsync())!.Value.GetProperty("items").EnumerateArray());
        var selected = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
        await selected.Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var input = page.GetByLabel("输入问题");
        async Task<IResponse> AskAsync(string question)
        {
            await input.FillAsync(question);
            // 答复片段可能先于终态到达。点击会等发送按钮重新可用。
            return await page.RunAndWaitForResponseAsync(
                () => page.GetByRole(AriaRole.Button, new() { Name = "发送", Exact = true }).ClickAsync(),
                r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        }
        async Task<JsonElement> ReadAsync(string path) => await page.EvaluateAsync<JsonElement>(
            "async path => (await fetch(path)).json()", path);
        const string query = "BS-9 E003 冷却泵轴承温度上限";
        var reply = await AskAsync(query);
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        var segment = Assert.Single((await ReadAsync(run)).GetProperty("segments").EnumerateArray());
        Assert.Contains("73℃", segment.GetProperty("text").GetString());
        var id = Assert.Single(segment.GetProperty("evidenceIds").EnumerateArray()).GetString();
        var evidence = await ReadAsync(run + "/evidence/" + id);
        foreach (var key in new[] { "fileId", "versionId" })
            Assert.Equal(item.GetProperty(key).GetGuid(), evidence.GetProperty("source").GetProperty(key).GetGuid());
        Assert.Equal(7, evidence.GetProperty("locator").GetProperty("first").GetInt32());
        Assert.Equal(7, evidence.GetProperty("locator").GetProperty("last").GetInt32());
        await page.GetByText("sample.txt · V3 · 第 7 行").WaitForAsync();
        var sent = site.ModelInput;
        var parts = JsonSerializer.Deserialize<JsonElement>(sent);
        Assert.Equal(query, parts[0].GetProperty("content").GetString());
        var part = Assert.Single(parts.EnumerateArray(), x => x.GetProperty("kind").GetString() == "document");
        var candidate = JsonSerializer.Deserialize<JsonElement>(part.GetProperty("content").GetString()!);
        Assert.Equal(id, candidate.GetProperty("evidenceId").GetString());
        Assert.Equal("E003 上限为 73℃。", candidate.GetProperty("excerpt").GetString());
        foreach (var key in new[] { "fileId", "versionId" })
            Assert.Equal(item.GetProperty(key).GetGuid(), candidate.GetProperty(key).GetGuid());
        foreach (var hidden in new[] { "90℃", "85℃", "99℃", "67℃", "guide-5" })
            Assert.DoesNotContain(hidden, sent);
        await site.AssertExpansionAuditAsync("ApiAllowed");
        var gap = await AskAsync("BS-9 E003 的事故原因？");
        Assert.Equal(202, gap.Status);
        await page.GetByText("证据不足", new() { Exact = false }).First.WaitForAsync();
        Assert.Equal(sent, site.ModelInput);

        site.RevokeBeforeExpansion();
        // 从同一浏览器重新发起原提问，一次性取得拒绝响应和正文。
        var denied = await page.EvaluateAsync<JsonElement>("""
            async ([url, question]) => {
                const response = await fetch(url, {
                    method: 'POST', headers: {'X-Nexus-CSRF':'1', 'Content-Type':'application/json'},
                    body: JSON.stringify({...JSON.parse(question), requestId: crypto.randomUUID()})
                });
                return { status: response.status, body: await response.text() };
            }
            """, new object[] { reply.Url, reply.Request.PostData! });
        Assert.Equal(403, denied.GetProperty("status").GetInt32());
        await site.AssertExpansionAuditAsync("ApiDenied");
        Assert.DoesNotContain("73℃", denied.GetProperty("body").GetString());
        Assert.Equal(sent, site.ModelInput);
    }
}
