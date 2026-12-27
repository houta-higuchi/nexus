using System.Text.Json;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileMultipleLaunchBrowserTests
{
    public FileMultipleLaunchBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task Ten_ordered_versions_survive_SSO_and_refresh_but_one_invalid_item_blocks_the_whole_conversation()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        site.AddDocuments();
        await site.StartLaunchAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        var expected = new[] { "sample.txt · V3", "sample.txt · V2" }
            .Concat(Enumerable.Range(5, 8).Reverse().Select(i => $"guide-{i}.txt · V1")).ToArray();
        string? unused = null;
        foreach (var mobile in new[] { false, true })
        {
            await page.SetViewportSizeAsync(mobile ? 390 : 1366, mobile ? 812 : 860);
            var list = await page.RunAndWaitForResponseAsync(
                () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
            Assert.Equal(200, list.Status);
            var current = (await list.JsonAsync())!.Value.GetProperty("items").EnumerateArray().ToArray();
            var manual = current.Single(item => item.GetProperty("fileName").GetString() == "sample.txt");
            ILocator Row(string name) => page.Locator("article").Filter(new() { HasText = name });
            var details = await page.RunAndWaitForResponseAsync(
                () => Row(expected[0]).GetByRole(AriaRole.Button, new() { Name = "版本详情" }).ClickAsync(),
                r => r.Url.EndsWith("/qa/versions", StringComparison.Ordinal));
            var versions = (await details.JsonAsync())!.Value.GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal([3, 2, 1], versions.Select(v => v.GetProperty("version").GetInt32()));
            var items = new[] { manual, versions[1] }.Concat(current.Where(x => x.GetProperty("fileName").GetString() != "sample.txt")
                .OrderByDescending(x => int.Parse(x.GetProperty("fileName").GetString()![6..^4]))).ToArray();
            async Task<JsonElement> SubmitPairAsync() => JsonSerializer.Deserialize<JsonElement>(await page.EvaluateAsync<string>("""
                async items => {
                    const reply = await fetch('/api/file/assistant-launches', {
                        method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                        body:JSON.stringify({requestId:crypto.randomUUID(), items:JSON.parse(items).map(({fileId,versionId}) =>
                            ({fileId,versionId,selection:'fixed'}))})
                    });
                    return JSON.stringify({status: reply.status, body: await reply.json()});
                }
                """, JsonSerializer.Serialize(new[] { items[0], items[^1] })));
            if (!mobile)
            {
                var probe = await page.EvaluateAsync<JsonElement>("""
                    async payload => {
                        const [all, oldest] = JSON.parse(payload);
                        const submit = async (items, requestId = crypto.randomUUID()) => {
                            const response = await fetch('/api/file/assistant-launches', {
                                method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                                body:JSON.stringify({requestId,items})
                            });
                            return response.ok ? (await response.json()).launchId : response.status;
                        };
                        const fixed = ({fileId,versionId}) => ({fileId,versionId,selection:'fixed'});
                        const items = all.map(fixed), request = crypto.randomUUID();
                        return {
                            launch: await submit([...items, items[1]], request),
                            retry: await submit(items, request),
                            reordered: await submit(items.toReversed(), request),
                            stale: await submit([...items, {...items[1],selection:'current'}]),
                            empty: await submit([]), extra: await submit([...items, fixed(oldest)]),
                            missing: await submit([items[0], {fileId:items[1].fileId,selection:'fixed'}])
                        };
                    }
                    """, JsonSerializer.Serialize(new object[] { items, versions[2] }));
                Assert.True(probe.GetProperty("launch").ValueKind == JsonValueKind.String, "Multi-launch " + probe.GetProperty("launch"));
                Assert.Equal(probe.GetProperty("launch").GetString(), probe.GetProperty("retry").GetString());
                Assert.Equal(409, probe.GetProperty("reordered").GetInt32());
                Assert.Equal(404, probe.GetProperty("stale").GetInt32());
                foreach (var key in new[] { "empty", "extra", "missing" })
                    Assert.Equal(400, probe.GetProperty(key).GetInt32());
                foreach (var fault in new[] { "changeVersion", "injectFile" })
                {
                    site.LaunchFault = fault;
                    site.LaunchStage = null;
                    var denied = await SubmitPairAsync();
                    Assert.Equal(403, denied.GetProperty("status").GetInt32());
                    Assert.Equal("/internal/ai/file-launches 403", site.LaunchStage);
                    var error = denied.GetProperty("body");
                    Assert.False(error.TryGetProperty("launchId", out _));
                    Assert.Equal(["code", "correlationId"], error.EnumerateObject().Select(field => field.Name).Order().ToArray());
                    Assert.Equal("Operation", error.GetProperty("code").GetString());
                    Assert.False(string.IsNullOrWhiteSpace(error.GetProperty("correlationId").GetString()));
                }
                site.LaunchFault = null;
            }
            else
            {
                unused = (await SubmitPairAsync()).GetProperty("body").GetProperty("launchId").GetString();
                Assert.True(Guid.TryParse(unused, out _));
            }
            async Task BackAsync() => await page.GetByRole(AriaRole.Button, new() { Name = "返回列表" }).ClickAsync();
            Task AddAsync(string name) => Row(name).GetByRole(AriaRole.Button, new() { Name = "加入选择" }).ClickAsync();
            await BackAsync();
            await AddAsync(expected[0]);
            await Row(expected[0]).GetByRole(AriaRole.Button, new() { Name = "版本详情" }).ClickAsync();
            await Row(expected[0]).GetByRole(AriaRole.Button, new() { Name = "取消选择" }).WaitForAsync();
            await AddAsync(expected[1]);
            await BackAsync();
            foreach (var name in expected.Skip(2)) await AddAsync(name);
            await Row(expected[0]).GetByRole(AriaRole.Button, new() { Name = "版本详情" }).ClickAsync();
            Assert.True(await Row("sample.txt · V1").GetByRole(AriaRole.Button, new() { Name = "加入选择" }).IsDisabledAsync());
            var selection = page.GetByRole(AriaRole.Region, new() { Name = "已选资料" });
            Assert.Equal(expected, await selection.Locator("li strong").AllTextContentsAsync());
            var launch = await page.RunAndWaitForResponseAsync(
                () => selection.Locator("button.ant-btn-primary").ClickAsync(), site.FileHome + "api/file/assistant-launches");
            Assert.Equal(200, launch.Status);
            var sent = JsonSerializer.Deserialize<JsonElement>(launch.Request.PostData!).GetProperty("items").EnumerateArray().ToArray();
            Assert.Equal(10, sent.Length);
            for (var i = 0; i < sent.Length; i++)
            {
                foreach (var key in new[] { "fileId", "versionId" })
                    Assert.Equal(items[i].GetProperty(key).GetGuid(), sent[i].GetProperty(key).GetGuid());
                Assert.Equal(i == 1 ? "fixed" : "current", sent[i].GetProperty("selection").GetString());
            }
            await page.WaitForURLAsync(site.Home + "?fileConversation=*");
            var scope = page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" });
            await scope.WaitForAsync();
            Assert.Equal(expected, await scope.Locator("span").AllTextContentsAsync());
            await page.ReloadAsync();
            await scope.WaitForAsync();
            Assert.Equal(expected, await scope.Locator("span").AllTextContentsAsync());
        }
        await site.InvalidateDocumentAsync();
        var deniedBodies = await page.EvaluateAsync<string>("""
            async launchId => {
                const id = new URL(location.href).searchParams.get('fileConversation');
                const read = await fetch('/api/ai/file-qa/conversations/' + id);
                const redeem = await fetch('/api/ai/file-qa/launches/redeem', {
                    method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                    body:JSON.stringify({requestId:crypto.randomUUID(),launchId})
                });
                if (read.status !== 404 || redeem.status !== 409) throw Error('Invalid version was not rejected');
                return (await read.text()) + (await redeem.text());
            }
            """, unused).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.DoesNotContain(".txt", deniedBodies);
        Assert.DoesNotContain("launchFiles", deniedBodies);
        var blocked = await page.RunAndWaitForResponseAsync(() => page.ReloadAsync(),
            r => r.Url.Contains("/api/ai/file-qa/conversations/", StringComparison.Ordinal));
        Assert.Equal(404, blocked.Status);
        await page.GetByText("无法确认所选文件或版本", new() { Exact = false }).WaitForAsync();
        Assert.Empty(await page.GetByText(".txt").AllAsync());
        var refused = await page.RunAndWaitForResponseAsync(() => page.GotoAsync(site.Home + "?launch=" + unused),
            site.Home + "api/ai/file-qa/launches/redeem");
        Assert.Equal(409, refused.Status);
        await page.GetByText("无法确认所选文件或版本", new() { Exact = false }).WaitForAsync();
        Assert.Empty(await page.GetByLabel("输入问题").AllAsync());
    }
}
