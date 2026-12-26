using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class AssistantSsoTests
{
    public AssistantSsoTests()
    {
    }

    [AiBrowserFact]
    public async Task Two_users_sign_in_but_only_the_owner_can_read_or_stream_a_personal_conversation()
    {
        await using var site = new AiBrowserFixture("Assistant", "Personal");
        await site.StartAsync("Assistant.Personal");
        await using var first = await site.NewContextAsync();
        var page = await site.LoginAsync(first, "alice");
        const string catalog = "/api/ai/assistants";
        async Task<int> GetAsync(IPage tab, string path) =>
            await tab.EvaluateAsync<int>("async path => (await fetch(path)).status", path);
        Assert.Equal(200, await GetAsync(page, catalog));
        Assert.Equal(200, await site.DirectAsync(catalog));
        const string closed = "/api/ai/tasks";
        Assert.Equal(0, await page.GetByText("我的任务").CountAsync());
        Assert.Equal(0, await page.GetByText("历史会话").CountAsync());
        Assert.Equal(404, await GetAsync(page, closed));
        Assert.Equal(0, site.Count(closed));
        await page.GetByLabel("选择助手").SelectOptionAsync("writer");
        await page.GetByLabel("模型模式").SelectOptionAsync("deep");
        await page.GetByLabel("输入问题").FillAsync("准备会议");
        var submitted = await page.RunAndWaitForResponseAsync(
            () => page.GetByRole(AriaRole.Button, new() { Name = "发送", Exact = true }).ClickAsync(),
            response => response.Url.EndsWith("/messages", StringComparison.Ordinal));
        Assert.Equal(202, submitted.Status);
        var conversation = new Uri(submitted.Url).AbsolutePath[..^"/messages".Length];
        var run = (await submitted.JsonAsync())!.Value.GetProperty("runId").GetString();
        var events = $"/api/ai/runs/{run}/events";
        await page.Locator(".reply:not(.running)").Filter(new() { HasText = "散会前确认" }).WaitForAsync();
        Assert.True(await page.Locator("[data-segment]").CountAsync() > 1);
        Assert.True(site.Count(events) > 0);
        Assert.Equal(0, await page.GetByText("反馈问题").CountAsync());
        await page.ReloadAsync();
        await page.Locator(".reply:not(.running)").Filter(new() { HasText = "散会前确认" }).WaitForAsync();
        Assert.Equal(1, site.Count(new Uri(submitted.Url).AbsolutePath));
        Assert.Equal(200, await GetAsync(page, conversation));
        await using var second = await site.NewContextAsync();
        var other = await site.LoginAsync(second, "bob");
        Assert.Equal(200, await GetAsync(other, catalog));
        foreach (var path in new[] { conversation, events })
        {
            Assert.Equal(404, await GetAsync(other, path));
            Assert.Equal(404, await site.DirectAsync(path));
        }

        await site.GrantAsync();
        var before = site.Count(catalog);
        Assert.Equal(403, await GetAsync(other, catalog));
        Assert.Equal(before, site.Count(catalog));
        Assert.Equal(403, await site.DirectAsync(catalog));
        await site.AssertDenialsAsync();

        await site.GrantAsync("Assistant.Personal");
        Assert.Equal(200, await GetAsync(other, catalog));
        await site.DisableAsync("Personal.Create");
        before = site.Count(catalog);
        Assert.Equal(503, await GetAsync(other, catalog));
        Assert.Equal(before, site.Count(catalog));
        Assert.Equal(503, await site.DirectAsync(catalog));
    }
}
