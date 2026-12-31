using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class FileLaunchBrowserTests
{
    public FileLaunchBrowserTests()
    {
    }

    [AiBrowserFact]
    public async Task File_Admin_launch_is_pinned_to_the_seen_version_through_SSO_and_double_redemption()
    {
        await using var site = new AiBrowserFixture("Assistant", "FileQa");
        await site.StartLaunchAsync();
        await using var context = await site.NewContextAsync();
        var page = await site.LoginToIamAsync(context, "bob");
        var origin = site.Home;
        const string redeem = "/api/ai/file-qa/launches/redeem";
        var receipt = "";
        string? start = null;
        async Task<string> OpenAsync(bool mobile)
        {
            await page.SetViewportSizeAsync(mobile ? 390 : 1366, mobile ? 812 : 860);
            start = null;
            var choices = await page.RunAndWaitForResponseAsync(
                () => page.GotoAsync(site.FileHome + "#/file-qa"), site.FileHome + "api/file/qa/files");
            Assert.Equal(200, choices.Status);
            await page.GetByText("sample.txt · V" + (mobile ? 4 : 3)).WaitForAsync();
            if (!mobile)
            {
                foreach (var fault in new[] { "source", "target", "assistantId" })
                {
                    site.LaunchFault = fault;
                    Assert.Equal(403, await page.EvaluateAsync<int>("""
                        async () => {
                            const {fileId, versionId} = (await (await fetch('/api/file/qa/files')).json()).items[0];
                            return (await fetch('/api/file/assistant-launches', {
                                method:'POST', headers:{'Content-Type':'application/json','X-Nexus-CSRF':'1'},
                                body:JSON.stringify({requestId:crypto.randomUUID(),items:[{fileId,versionId,selection:'current'}]})
                            })).status;
                        }
                        """));
                }
                site.LaunchFault = null;
            }
            if (mobile)
            {
                var file = (await choices.JsonAsync())!.Value.GetProperty("items")[0].GetProperty("fileId").GetString();
                var lookup = page.GetByPlaceholder("文件 UUID");
                Assert.True(await lookup.IsVisibleAsync());
                await lookup.FillAsync(file!);
                await lookup.PressAsync("Enter");
                await page.GetByText("sample.txt · V3").WaitForAsync();
            }
            if (mobile)
            {
                var status = await page.EvaluateAsync<int>("""
                    async () => {
                        const headers = {'Content-Type':'application/json','X-Nexus-CSRF':'1'};
                        const current = (await (await fetch('/api/file/qa/files')).json()).items[0];
                        const versions = await fetch('/api/file/files/' + current.fileId + '/qa/versions');
                        const versionId = (await versions.json()).items.find(row => row.version === 3).versionId;
                        const items = [{fileId: current.fileId, versionId, selection:'current'}];
                        return (await fetch('/api/file/assistant-launches', {
                            method:'POST', headers, body:JSON.stringify({requestId:crypto.randomUUID(),items})
                        })).status;
                    }
                    """);
                Assert.Equal(404, status);
            }
            var chosen = page.Locator("article").Filter(new() { HasText = "sample.txt · V3" });
            var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var proceed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task HoldAsync(IRoute route)
            {
                entered.TrySetResult();
                await proceed.Task.WaitAsync(TimeSpan.FromSeconds(50));
                await route.ContinueAsync();
            }
            await page.RouteAsync(origin.TrimEnd('/') + redeem, HoldAsync);
            site.LaunchStage = null;
            var result = await page.RunAndWaitForResponseAsync(
                () => chosen.Locator("button.ant-btn-primary").ClickAsync(),
                r => r.Url.EndsWith("/assistant-launches", StringComparison.Ordinal));
            Assert.True(result.Status == 200, "launch " + result.Status + " " + site.LaunchStage);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(60));
            var prefix = origin + "?launch=";
            Assert.True(start?.StartsWith(prefix, StringComparison.Ordinal) == true);
            receipt = start![prefix.Length..];
            Assert.True(Guid.TryParseExact(receipt, "D", out _));
            var tab = await context.NewPageAsync();
            tab.SetDefaultTimeout(60000);
            var endpoint = origin.TrimEnd('/') + redeem;
            var firstReply = page.WaitForResponseAsync(endpoint);
            var secondReply = tab.WaitForResponseAsync(endpoint);
            var second = tab.WaitForRequestAsync(endpoint);
            await tab.GotoAsync(prefix + receipt);
            await second;
            proceed.TrySetResult();
            Assert.Equal(200, (await firstReply).Status);
            Assert.Equal(200, (await secondReply).Status);
            await page.WaitForURLAsync(origin + "?fileConversation=*");
            await page.UnrouteAsync(origin.TrimEnd('/') + redeem);
            await tab.WaitForURLAsync(origin + "?fileConversation=*");
            Assert.Equal(page.Url, tab.Url);
            await tab.CloseAsync();
            var scope = page.GetByRole(AriaRole.Region, new() { Name = "仅选中资料" });
            await scope.WaitForAsync();
            Assert.Contains("sample.txt · V3", await scope.InnerTextAsync());
            Assert.DoesNotContain("V4", await scope.InnerTextAsync());
            Assert.Empty(await page.GetByLabel("输入问题").AllAsync());
            return page.Url;
        }

        await page.RouteAsync(origin + "?launch=*", async route =>
        {
            if (start == null)
            {
                start = route.Request.Url;
                Assert.False(route.Request.Headers.ContainsKey("referer"));
            }
            if (!site.Published) await site.PublishNextAsync();
            await route.ContinueAsync();
        });
        var first = await OpenAsync(false);
        Assert.NotEqual(first, await OpenAsync(true));
        async Task<int> RetryAsync(IPage tab, bool temporary = false) => await tab.EvaluateAsync<int>("""
            async ([path, launchId, temporary]) => (await fetch(path, {
              method:'POST', headers:{'X-Nexus-CSRF':'1','Content-Type':'application/json'},
              body: JSON.stringify({requestId:crypto.randomUUID(), launchId, temporary})
            })).status
            """, new object[] { redeem, receipt, temporary });
        Assert.Equal(200, await RetryAsync(page));
        Assert.Equal(409, await RetryAsync(page, true));
        await using var other = await site.NewContextAsync();
        var alice = await site.LoginAsync(other, "alice");
        Assert.Equal(409, await RetryAsync(alice));
        await site.RevokeLaunchAsync();
        Assert.Equal(409, await RetryAsync(page));
        await page.ReloadAsync();
        await page.GetByText("无法确认所选文件或版本", new() { Exact = false }).WaitForAsync();
        Assert.Empty(await page.GetByText("sample.txt", new() { Exact = false }).AllAsync());
    }
}
