using System.Text.Json;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileDisclosureBrowserTests
{
    [AiBrowserFact]
    public async Task Only_original_positions_sent_to_the_user_count_against_the_version()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartExcerptAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "sample.txt · V3" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var conversation = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last();
        await page.GetByLabel("输入问题").WaitForAsync();
        async Task<string> ReadAsync(string url, string after = "0") => await page.EvaluateAsync<string>("""
            async ([path,after]) => {
                const reply = await fetch(path, path.endsWith('/events') ? {headers:{'Last-Event-ID':after}} : {});
                if (!reply.ok) throw Error(path + ' ' + reply.status);
                return reply.text();
            }
            """, new[] { url, after });
        var selection = JsonSerializer.Deserialize<JsonElement>(await ReadAsync(conversation)).GetProperty("launchFiles")[0];
        async Task<string> AskAsync(string code) => await page.EvaluateAsync<string>("""
            async ([path, fileId, versionId, code]) => {
                const body = {intent:'ask', requestId:crypto.randomUUID(), text:code+' 的温度上限是多少？',
                  scope:{mode:'selectedOnly',files:[{fileId,versionId}]}};
                const reply = await fetch(path+'/messages', {method:'POST',headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                  body:JSON.stringify(body)});
                if (!reply.ok) throw Error('ask ' + reply.status);
                return '/api/ai/file-qa/runs/' + (await reply.json()).runId;
            }
            """, new[] { conversation, selection.GetProperty("fileId").GetString(), selection.GetProperty("versionId").GetString(), code });
        static string Evidence(string run, string snapshot) => run + "/evidence/" +
            JsonSerializer.Deserialize<JsonElement>(snapshot).GetProperty("segments")[0].GetProperty("evidenceIds")[0].GetString();

        // 132 visible characters. Only one of the two 13-character clauses fits.
        var skipped = await AskAsync("E002");
        Assert.DoesNotContain("85℃", await ReadAsync(skipped + "/events", "1"));
        var current = await AskAsync("E001");
        const string clause = "E001 上限为 75℃。";
        Assert.Contains(clause, await ReadAsync(current + "/events"));
        var snapshot = await ReadAsync(current);
        var citation = Evidence(current, snapshot);
        Assert.Contains(clause, snapshot);
        Assert.Contains(clause, await ReadAsync(citation));
        Assert.Contains(clause, await ReadAsync(current + "/events"));
        var history = await ReadAsync(conversation);
        Assert.Contains(clause, history);
        var limited = await ReadAsync(skipped);
        Assert.Contains("85℃", limited);
        foreach (var result in new[] { history, limited, await ReadAsync(skipped + "/events"), await ReadAsync(Evidence(skipped, limited)) })
            Assert.DoesNotContain("上限为 85℃", result);
        await page.ReloadAsync();
        await page.GetByText("第 4 行", new() { Exact = false }).First.WaitForAsync();
        Assert.Contains(clause, await page.Locator("article").InnerTextAsync());
        await site.RevokeMeterAsync();
        foreach (var path in new[] { current, citation, conversation, current + "/events" })
            Assert.DoesNotContain(clause, await ReadAsync(path));
        Assert.Contains("75℃", await ReadAsync(current));
        await site.RestoreExcerptAsync();
        Assert.Contains(clause, await ReadAsync(current));
        Assert.DoesNotContain("上限为 85℃", await ReadAsync(skipped));
        await site.RecycleManualAsync(false);
        Assert.False(await page.EvaluateAsync<bool>("async path => (await fetch(path)).ok", current));
        await site.RecycleManualAsync(true);
        Assert.Contains(clause, await ReadAsync(current));
        Assert.DoesNotContain("上限为 85℃", await ReadAsync(skipped));
        const string delete = "async path => (await fetch(path,{method:'DELETE',headers:{'X-Nexus-CSRF':'1'}})).status";
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        Assert.Equal(404, await alice.EvaluateAsync<int>(delete, conversation));
        Assert.Equal(204, await page.EvaluateAsync<int>(delete, conversation));
        Assert.Equal(404, await page.EvaluateAsync<int>("async path => (await fetch(path)).status", current));
        await page.GotoAsync(site.FileHome + "#/file-qa");
        await page.Locator("article").Filter(new() { HasText = "sample.txt · V3" }).Locator("button.ant-btn-primary").ClickAsync();
        await page.WaitForURLAsync(site.Home + "?fileConversation=*");
        var previous = conversation;
        conversation = "/api/ai/file-qa/conversations/" + page.Url.Split('=').Last();
        Assert.NotEqual(previous, conversation);
        await page.GetByLabel("输入问题").WaitForAsync();
        var fresh = await ReadAsync(await AskAsync("E002"));
        Assert.Contains("85℃", fresh);
        Assert.DoesNotContain("上限为 85℃", fresh);
        Assert.Contains(clause, await ReadAsync(await AskAsync("E001")));
    }
}
