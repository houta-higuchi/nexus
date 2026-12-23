using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.Applications;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class PortalTests
{
    public PortalTests()
    {
    }

    [BrowserFact]
    public async Task Direct_login_lists_only_enabled_grants_and_opens_a_new_tab()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(new TestClock(), includeFile: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, async services =>
        {
            var db = await services.Contexts.GetDbContextAsync();
            db.Applications.Add(new BusinessApplication("Desk", "My Desk", "https://desk.test/", true));
            db.Applications.Add(new BusinessApplication("Old", "Old", "https://old.test/", false));
            await services.Permissions.SeedAsync("R", "Reader", ["Desk.Access", "Old.Access"]);
            var user = new IdentityUser(Guid.NewGuid(), "empty", "empty@example.org");
            Assert.True((await services.Users.CreateAsync(user, site.Password)).Succeeded);
        });

        async Task<IPage> LoginAsync(IBrowserContext context, string name)
        {
            var page = await context.NewPageAsync();
            await page.GotoAsync(site.Settings["Issuer"]!);
            await page.GetByLabel("用户名").FillAsync(name);
            await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
            await page.Locator("[type=submit]").ClickAsync();
            await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "全部应用" })).ToBeVisibleAsync(new() { Timeout = 30000 });
            return page;
        }

        await using var context = await site.NewContextAsync();
        var portal = await LoginAsync(context, "reader");
        Assert.Equal(400, (await context.APIRequest.GetAsync(site.Settings["Issuer"] + "auth/apps?page=0")).Status);
        Assert.Equal(0, (await (await context.APIRequest.GetAsync(site.Settings["Issuer"] + "auth/apps?page=2"))
            .JsonAsync())!.Value.GetArrayLength());
        var cards = portal.GetByRole(AriaRole.Navigation).GetByRole(AriaRole.Link);
        await Expect(cards).ToHaveTextAsync(new[] { "IAM", "My Desk" });
        var search = portal.GetByRole(AriaRole.Searchbox);
        await search.FillAsync("desk");
        await Expect(cards).ToHaveTextAsync(new[] { "My Desk" });
        await Expect(cards).ToHaveAttributeAsync("href", "https://desk.test/");
        await search.FillAsync("IAM");
        var iam = await portal.RunAndWaitForPopupAsync(() => cards.ClickAsync());
        await Expect(iam.Locator("#app")).ToContainTextAsync("reader", new() { Timeout = 30000 });
        await iam.GetByRole(AriaRole.Link, new() { Name = "个人中心" }).ClickAsync();
        await iam.WaitForURLAsync(site.Settings["Issuer"] + "profile");
        await Expect(iam.GetByRole(AriaRole.Heading, new() { Name = "个人资料" })).ToBeVisibleAsync(new() { Timeout = 30000 });
        await iam.GotoAsync(site.Home);
        await iam.GetByRole(AriaRole.Button, new() { Name = "切换应用" }).ClickAsync();
        var menu = iam.GetByRole(AriaRole.Navigation, new() { Name = "应用列表" });
        await Expect(menu.GetByRole(AriaRole.Link)).ToHaveTextAsync(new[] { "IAM", "My Desk", "全部应用" });
        await Expect(iam.GetByRole(AriaRole.Link, new() { Name = "个人中心" })).ToHaveAttributeAsync("href", "/bff/profile");
        await menu.GetByText("全部应用").ClickAsync();
        await iam.WaitForURLAsync(site.Settings["Issuer"]!);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, async services =>
        {
            var users = services.Users;
            Assert.True((await users.RemoveFromRoleAsync((await users.FindByNameAsync("reader"))!, "Reader")).Succeeded);
        });
        await iam.GotoAsync(site.Home);
        await Expect(iam.Locator("body")).ToContainTextAsync("403 无权访问此应用", new() { Timeout = 30000 });
        await iam.GetByText("返回门户").ClickAsync();
        await Expect(iam.GetByText("联系管理员")).ToBeVisibleAsync();
        await using var other = await site.NewContextAsync();
        var empty = await LoginAsync(other, "empty");
        await Expect(empty.GetByText("联系管理员", new() { Exact = false })).ToBeVisibleAsync();
        await empty.GetByText("退出登录").ClickAsync();
        await Expect(empty.GetByLabel("用户名")).ToBeVisibleAsync();
    }
}
