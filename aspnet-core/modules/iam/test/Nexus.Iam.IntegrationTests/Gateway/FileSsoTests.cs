using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class FileSsoTests
{
    public FileSsoTests()
    {
    }

    [BrowserFact]
    public async Task File_uses_the_same_login_but_its_own_grants_and_ticket()
    {
        await using var site = new BrowserFixture();
        var clock = new TestClock();
        var logout = new BrowserFixture.DelayedLogout();
        await site.StartAsync(clock, includeFile: true, logout: logout);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, async services =>
        {
            var users = services.Users;
            var roles = services.Roles;
            async Task CreateAsync(string name, string[] grants)
            {
                var user = new IdentityUser(Guid.NewGuid(), name, name + "@example.org");
                Assert.True((await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), name))).Succeeded);
                Assert.True((await users.CreateAsync(user, site.Password)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, name)).Succeeded);
                await services.Permissions.SeedAsync("R", name, grants);
            }
            await CreateAsync("operator", ["IAM.Access", "File.Access", "File.Workbench"]);
            await CreateAsync("visitor", ["IAM.Access", "File.Access"]);
        });

        async Task<IPage> OpenAsync(IBrowserContext context, string name)
        {
            var page = await context.NewPageAsync();
            page.SetDefaultTimeout(60000);
            await page.GotoAsync(site.Home);
            await page.GetByLabel("用户名").FillAsync(name);
            await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
            await page.Locator("[type=submit]").ClickAsync();
            await Expect(page.Locator("#app")).ToContainTextAsync(name, new() { Timeout = 30000 });
            if (name == "operator")
            {
                await page.GetByRole(AriaRole.Button, new() { Name = "切换应用" }).ClickAsync();
                await page.GetByRole(AriaRole.Navigation, new() { Name = "应用列表" }).GetByText("File").ClickAsync();
            }
            else await page.GotoAsync(site.FileHome);
            if (name != "reader")
            {
                await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "文件资源管理器" }))
                    .ToBeVisibleAsync(new() { Timeout = 30000 });
                await page.GetByRole(AriaRole.Link, new() { Name = "文件工作台" }).ClickAsync();
            }
            return page;
        }

        await using var context = await site.NewContextAsync();
        var page = await OpenAsync(context, "operator");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "文件工作台" })).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(page.Locator("#app")).ToContainTextAsync("operator");
        await page.GetByRole(AriaRole.Button, new() { Name = "切换应用" }).ClickAsync();
        var apps = page.GetByRole(AriaRole.Navigation, new() { Name = "应用列表" });
        await Expect(apps.GetByRole(AriaRole.Link)).ToHaveTextAsync(new[] { "File", "IAM", "全部应用" });
        await Expect(apps.GetByText("IAM")).ToHaveAttributeAsync("href", site.Home);
        await Expect(page.GetByRole(AriaRole.Link, new() { Name = "个人中心" })).ToHaveAttributeAsync("href", "/bff/profile");
        await page.GetByText("查看工作台详情").ClickAsync();
        await Expect(page.Locator("#app")).ToContainTextAsync("当前账号：operator");
        await Expect(page.Locator("a").Filter(new() { HasText = "切换应用" })).ToHaveAttributeAsync("href", "/bff/portal");
        await Expect(page.GetByText("退出所有应用")).ToBeVisibleAsync();

        var iam = Assert.Single(await context.CookiesAsync(new[] { site.Home }));
        var file = Assert.Single(await context.CookiesAsync(new[] { site.FileHome }));
        Assert.Equal("__Host-Nexus.iam-web", iam.Name);
        Assert.Equal("__Host-Nexus.file-web", file.Name);
        Assert.True(file.HttpOnly && file.Secure && file.SameSite == SameSiteAttribute.Lax);
        Assert.Equal("file.test", file.Domain);
        Assert.False(iam.Value == file.Value);
        static Task<int> StatusAsync(IPage p, string path) =>
            p.EvaluateAsync<int>("async path => (await fetch(path)).status", path);
        Assert.Equal(404, await StatusAsync(page, "/api/users"));
        Assert.Equal(200, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await using var replay = await site.NewContextAsync();
        await replay.AddCookiesAsync(new[]
        {
            new Cookie { Name = file.Name, Value = iam.Value, Url = site.FileHome, Secure = true },
            new Cookie { Name = iam.Name, Value = file.Value, Url = site.Home, Secure = true }
        });
        var replayPage = await replay.NewPageAsync();
        await replayPage.GotoAsync(site.FileHome + "favicon.ico");
        Assert.Equal(401, await StatusAsync(replayPage, "/bff/user"));
        Assert.Equal(401, (await replay.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await using var second = await site.NewContextAsync();
        var other = await OpenAsync(second, "operator");
        await Expect(other.GetByRole(AriaRole.Heading, new() { Name = "文件工作台" })).ToBeVisibleAsync(new() { Timeout = 30000 });
        Assert.Equal(403, await page.EvaluateAsync<int>("async () => (await fetch('/bff/logout',{method:'POST'})).status"));
        Assert.Equal(200, await StatusAsync(page, "/bff/user"));
        var replica = site.Replica!;
        replica.DefaultRequestHeaders.Add("Cookie", iam.Name + "=" + iam.Value);
        Assert.Equal(200, (int)(await replica.GetAsync("bff/user")).StatusCode);
        clock.Elapsed = TimeSpan.FromMinutes(16);
        var renewal = replica.GetAsync("bff/user");
        await page.GetByText("退出所有应用").ClickAsync();
        await page.WaitForURLAsync(site.Settings["Issuer"]!);
        Assert.DoesNotContain(await context.CookiesAsync(new[] { site.FileHome }), c => c.Name == file.Name);

        Assert.Contains((int)(await renewal).StatusCode, new[] { 200, 401 });
        Assert.Equal(401, (int)(await replica.GetAsync("bff/user")).StatusCode);
        Assert.Equal(401, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(200, (await second.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(200, await StatusAsync(other, "/bff/user"));
        var message = logout.Messages[site.Home + "bff/backchannel-logout"];
        var wrongAudience = logout.Messages[site.FileHome + "bff/backchannel-logout"];
        async Task<int> DeliverAsync(string payload) =>
            (await context.APIRequest.PostAsync(site.Home + "bff/backchannel-logout", new()
            {
                Headers = new Dictionary<string, string> { ["Content-Type"] = "application/x-www-form-urlencoded" },
                Data = payload
            })).Status;
        Assert.Equal(400, await DeliverAsync(wrongAudience));
        Assert.Equal(400, await DeliverAsync(message + "broken"));
        Assert.Equal(200, await DeliverAsync(message));
        Assert.Equal(200, await DeliverAsync(message));
        Assert.Equal(401, (int)(await replica.GetAsync("bff/user")).StatusCode);
        Assert.Equal(200, (await second.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await page.GotoAsync(site.Home + "bff/login");
        await page.GetByLabel("用户名").WaitForAsync();

        await other.GotoAsync(site.Home);
        await Expect(other.Locator("#app")).ToContainTextAsync("operator", new() { Timeout = 30000 });
        Assert.Equal(200, await other.EvaluateAsync<int>(
            "async () => (await fetch('/bff/logout',{method:'POST',headers:{'X-Nexus-CSRF':'1'}})).status"));
        await other.GotoAsync(site.FileHome + "favicon.ico");
        Assert.Equal(401, await StatusAsync(other, "/bff/user"));

        await using var limited = await site.NewContextAsync();
        var visitor = await OpenAsync(limited, "visitor");
        await Expect(visitor.GetByRole(AriaRole.Heading, new() { Name = "文件工作台" })).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(visitor.GetByText("查看工作台详情")).ToHaveCountAsync(0);
        Assert.Equal(403, await StatusAsync(visitor, "/bff/user/workbench"));

        await using var denied = await site.NewContextAsync();
        var blocked = await OpenAsync(denied, "reader");
        await Expect(blocked.GetByRole(AriaRole.Link, new() { Name = "返回门户" })).ToHaveAttributeAsync("href", "/", new() { Timeout = 30000 });
        await Expect(blocked.Locator("body")).ToContainTextAsync("403");
        Assert.Equal(403, (await blocked.ReloadAsync())!.Status);
        Assert.StartsWith(site.Settings["Issuer"] + "connect/authorize?", blocked.Url);
        Assert.DoesNotContain(await denied.CookiesAsync(new[] { site.FileHome }), c => c.Name == file.Name);

        await blocked.GetByText("返回门户").ClickAsync();
        await Expect(blocked.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link)).ToHaveTextAsync(new[] { "IAM" });

        await using var direct = await site.NewContextAsync();
        var login = await direct.NewPageAsync();
        await login.GotoAsync(site.FileHome);
        await Expect(login.GetByAltText("应用图标")).ToHaveAttributeAsync("src", "/icons/File.svg", new() { Timeout = 30000 });
        await Expect(login.GetByAltText("应用图标")).ToHaveJSPropertyAsync("complete", true);
        Assert.True(await login.GetByAltText("应用图标").EvaluateAsync<bool>("el => el.naturalWidth > 0"));
        await login.GetByLabel("用户名").FillAsync("reader");
        await login.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await login.Locator("[type=submit]").ClickAsync();
        await Expect(login.GetByRole(AriaRole.Alert)).ToContainTextAsync("403");
        await Expect(login.GetByText("返回门户")).ToHaveAttributeAsync("href", "/");
        await site.StopRedisAsync();
        Assert.Equal(503, await StatusAsync(visitor, "/bff/user/workbench"));
    }
}
