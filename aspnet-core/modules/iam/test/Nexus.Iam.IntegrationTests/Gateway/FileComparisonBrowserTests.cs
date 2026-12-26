using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileComparisonBrowserTests
{
    [AiBrowserFact]
    public async Task Each_clause_keeps_its_own_version_and_losing_one_record_blocks_the_entire_comparison()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartComparisonAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        page.SetDefaultTimeout(90000);
        var list = await page.RunAndWaitForResponseAsync(
            () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
        var record = (await list.JsonAsync())!.Value.GetProperty("items").EnumerateArray()
            .Single(x => x.GetProperty("fileName").GetString() == "维修记录.txt");
        var manual = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
        var details = await page.RunAndWaitForResponseAsync(
            () => manual.GetByRole(AriaRole.Button, new() { Name = "版本详情" }).ClickAsync(),
            r => r.Url.EndsWith("/qa/versions", StringComparison.Ordinal));
        var versions = (await details.JsonAsync())!.Value.GetProperty("items");
        var expected = new[] { versions[1], versions[0], record };
        // 页面禁止重复添加同一版，故在同源提交边界重复 V2。
        var launch = await page.EvaluateAsync<string>("""
            async entries => {
                const fixed = JSON.parse(entries).map(({fileId,versionId}) => ({fileId,versionId,selection:'fixed'}));
                const response = await fetch('/api/file/assistant-launches', {
                    method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                    body: JSON.stringify({requestId:crypto.randomUUID(), items:[...fixed, fixed[0]]})
                });
                if (!response.ok) throw Error(String(response.status));
                return (await response.json()).launchId;
            }
            """, JsonSerializer.Serialize(expected));
        await page.GotoAsync(site.Home + "?launch=" + launch);
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var scope = page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" });
        await scope.WaitForAsync();
        string[] labels = ["sample.txt · V2", "sample.txt · V3", "维修记录.txt · V1"];
        Assert.Equal(labels, await scope.Locator("span").AllTextContentsAsync());
        var input = page.GetByLabel("输入问题");
        const string question = "比较 P017 冷却泵的压力上限和适用范围";
        async Task<IResponse> AskAsync(string text)
        {
            await input.FillAsync(text);
            return await page.RunAndWaitForResponseAsync(
                () => page.GetByRole(AriaRole.Button, new() { Name = "发送", Exact = true }).ClickAsync(),
                r => r.Url.EndsWith("/messages", StringComparison.Ordinal));
        }
        var reply = await AskAsync(question);
        Assert.Equal(202, reply.Status);
        var run = "/api/ai/file-qa/runs/" + (await reply.JsonAsync())!.Value.GetProperty("runId").GetString();
        async Task<JsonElement> GetAsync(string path) =>
            await page.EvaluateAsync<JsonElement>("async path => (await fetch(path)).json()", path);
        var segments = (await GetAsync(run)).GetProperty("segments");
        Assert.Equal(4, segments.GetArrayLength());
        Assert.Equal(200, await site.DirectAsync(run));
        var model = site.ModelInput;
        Assert.DoesNotContain("9MPa", model);
        Assert.DoesNotContain("8MPa", model);
        var parts = JsonSerializer.Deserialize<JsonElement>(model);
        Assert.Equal(4, parts.GetArrayLength());
        Assert.Equal(question, parts[0].GetProperty("content").GetString());
        string[] values = ["1.25MPa", "1.5MPa", "1.3MPa"];
        string[] scopes = ["一厂", "二厂", "适用范围未明确"];
        int[] lines = [2, 4, 3];
        var ids = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var fact = segments[i];
            Assert.Contains(values[i], fact.GetProperty("text").GetString());
            Assert.Contains(scopes[i], fact.GetProperty("text").GetString());
            var id = Assert.Single(fact.GetProperty("evidenceIds").EnumerateArray()).GetString()!;
            ids.Add(id);
            var evidence = await GetAsync(run + "/evidence/" + id);
            var candidate = JsonSerializer.Deserialize<JsonElement>(parts[i + 1].GetProperty("content").GetString()!);
            Assert.Equal(id, candidate.GetProperty("evidenceId").GetString());
            Assert.Contains(values[i], candidate.GetProperty("excerpt").GetString());
            foreach (var key in new[] { "fileId", "versionId" })
            {
                Assert.Equal(expected[i].GetProperty(key).GetGuid(), evidence.GetProperty("source").GetProperty(key).GetGuid());
                Assert.Equal(expected[i].GetProperty(key).GetGuid(), candidate.GetProperty(key).GetGuid());
            }
            Assert.Equal(lines[i], evidence.GetProperty("locator").GetProperty("first").GetInt32());
            Assert.Equal(lines[i], evidence.GetProperty("locator").GetProperty("last").GetInt32());
            await page.Locator("[data-segment]").Nth(i).GetByText($"{labels[i]} · 第 {lines[i]} 行").WaitForAsync();
        }
        Assert.Equal(3, ids.Distinct().Count());
        Assert.Equal(ids, segments[3].GetProperty("evidenceIds").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("数值不同", segments[3].GetProperty("text").GetString());
        Assert.Contains("无法确定", segments[3].GetProperty("text").GetString());
        await site.AssertDerivationAuditAsync("ApiAllowed");
        Assert.Equal(202, (await AskAsync("比较 P017 的事故原因")).Status);
        await page.GetByText("证据不足", new() { Exact = false }).First.WaitForAsync();
        Assert.Equal(model, site.ModelInput);
        site.InvalidateRecordBeforeModel();
        var denied = await page.EvaluateAsync<JsonElement>("""
            async ([url, previous]) => {
                const response = await fetch(url, {
                    method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                    body: JSON.stringify({...JSON.parse(previous),requestId:crypto.randomUUID()})
                });
                return {status:response.status, body:await response.text()};
            }
            """, new object[] { reply.Url, reply.Request.PostData! });
        Assert.Equal(403, denied.GetProperty("status").GetInt32());
        Assert.DoesNotContain("MPa", denied.GetProperty("body").GetString());
        Assert.Equal(model, site.ModelInput);
        Assert.Equal(403, await site.DirectAsync(run));
        foreach (var path in new[] { run, run + "/events", run + "/evidence/" + ids[0] })
        {
            var result = await page.EvaluateAsync<JsonElement>("""
                async path => { const r = await fetch(path); return {status:r.status,body:await r.text()}; }
                """, path);
            Assert.Equal(403, result.GetProperty("status").GetInt32());
            Assert.DoesNotContain("MPa", result.GetProperty("body").GetString());
        }
        await page.ReloadAsync();
        await page.GetByText("重新选择", new() { Exact = false }).First.WaitForAsync();
        Assert.DoesNotContain("MPa", await page.Locator("body").InnerTextAsync());
    }
}
