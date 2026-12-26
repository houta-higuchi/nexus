using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Gateway;

public sealed class AiAdminSsoTests
{
    public AiAdminSsoTests()
    {
    }

    [AiBrowserFact]
    public async Task Only_a_catalog_reader_can_view_tools_and_revocation_applies_to_the_next_requestAsync()
    {
        const string tools = "/api/ai-admin/tools";
        const string releases = tools + "/releases";
        await using var site = new AiBrowserFixture("AiAdmin", "Tools");
        await site.StartAsync("AiAdmin.Tools.Read");

        await using var assistant = await site.NewContextAsync();
        var ordinary = await site.LoginToIamAsync(assistant, "carol");
        var apps = await ordinary.EvaluateAsync<string[]>("""
            async () => (await (await fetch('/bff/user/apps')).json()).map(app => app.code)
            """);
        Assert.Contains("Assistant", apps);
        Assert.DoesNotContain("AiAdmin", apps);
        var initial = await ordinary.RunAndWaitForResponseAsync(() => ordinary.GotoAsync(site.Home),
            response => response.Url == site.Home + "api/ai-admin/tools");
        Assert.Equal(401, initial.Status);
        await ordinary.GetByText("403 无权访问此应用").WaitForAsync();
        Assert.Equal(403, (await ordinary.ReloadAsync())!.Status);
        Assert.Equal(0, site.Count(tools));

        await using var visitor = await site.NewContextAsync();
        var denied = await site.LoginAsync(visitor, "bob");
        await denied.GetByText("无权访问 AI Admin").WaitForAsync();
        Assert.DoesNotContain("device_query", await denied.Locator("body").InnerTextAsync());
        Assert.Equal(403, await denied.EvaluateAsync<int>("""
            async path => (await fetch(path, { headers: {
                'X-Nexus-Operation': 'AiAdmin.Tools.Read', 'X-Nexus-Permissions': 'AiAdmin.Tools.Read'
            } })).status
            """, tools));
        Assert.Equal(403, await site.DirectLatestAsync(tools));
        Assert.Equal(404, await denied.EvaluateAsync<int>("""
            async path => (await fetch(path, {
                method: 'POST', headers: { 'X-Nexus-CSRF': '1', 'Content-Type': 'application/json' },
                body: JSON.stringify({ name: 'device_query', version: '1', revision: 0, action: 'disable' })
            })).status
            """, releases));
        Assert.Equal(0, site.Count(tools));
        Assert.Equal(0, site.Count(releases));

        await using var reader = await site.NewContextAsync();
        var catalog = await site.LoginAsync(reader, "alice");
        await catalog.GetByText("合成设备温度查询").WaitForAsync();
        Assert.Equal(site.Home, catalog.Url);
        Assert.Contains("待启用", await catalog.Locator("article").InnerTextAsync());
        Assert.Equal(0, await catalog.GetByText("导入 HTTP 工具").CountAsync());
        Assert.Equal(0, await catalog.Locator("[aria-label=发布管理]").CountAsync());
        Assert.Equal(403, await catalog.EvaluateAsync<int>("async path => (await fetch(path)).status", releases));
        Assert.Equal(0, site.Count(releases));
        Assert.Equal(403, await site.DirectLatestAsync(releases));
        Assert.Equal(1, site.Count(tools));
        Assert.Equal(200, await site.DirectAsync(tools));

        await site.GrantAsync();
        await catalog.GetByText("刷新目录").ClickAsync();
        await catalog.GetByText("无权访问 AI Admin").WaitForAsync();
        Assert.DoesNotContain("device_query", await catalog.Locator("body").InnerTextAsync());
        Assert.Equal(1, site.Count(tools));
        Assert.Equal(403, await site.DirectAsync(tools));
        await site.AssertDenialsAsync();
    }
}
