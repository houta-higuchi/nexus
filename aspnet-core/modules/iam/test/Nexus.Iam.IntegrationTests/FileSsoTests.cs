using Microsoft.Playwright;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

public class FileSsoTests
{
    [BrowserFact]
    public async Task File_uses_the_same_login_but_its_own_grants_and_ticket()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeFile: true);
        await BootstrapTests.InspectAsync(site.Settings, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            var roles = services.GetRequiredService<IdentityRoleManager>();
            async Task CreateAsync(string name, string[] grants)
            {
                var user = new IdentityUser(Guid.NewGuid(), name, name + "@example.org");
                Assert.True((await roles.CreateAsync(new IdentityRole(Guid.NewGuid(), name))).Succeeded);
                Assert.True((await users.CreateAsync(user, site.Password)).Succeeded);
                Assert.True((await users.AddToRoleAsync(user, name)).Succeeded);
                await services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", name, grants);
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
            await page.GotoAsync(site.FileHome);
            return page;
        }

        await using var context = await site.NewContextAsync();
        var page = await OpenAsync(context, "operator");
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "文件工作台" })).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(page.Locator("#app")).ToContainTextAsync("operator");
        await page.GetByText("查看工作台详情").ClickAsync();
        await Expect(page.Locator("#app")).ToContainTextAsync("当前账号：operator");
        await Expect(page.Locator("a").Filter(new() { HasText = "切换应用" })).ToHaveAttributeAsync("href", "/bff/portal");
        await Expect(page.GetByText("退出本站")).ToBeVisibleAsync();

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
        await page.GetByText("退出本站").ClickAsync();
        await page.WaitForURLAsync(site.Settings["Issuer"]!);
        Assert.DoesNotContain(await context.CookiesAsync(new[] { site.FileHome }), c => c.Name == file.Name);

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
    }
}
