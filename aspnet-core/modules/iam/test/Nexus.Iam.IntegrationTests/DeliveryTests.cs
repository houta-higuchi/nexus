using Microsoft.Playwright;
using Xunit;
using static Microsoft.Playwright.Assertions;

public class DeliveryTests
{
    [BrowserFact]
    public async Task Bootstrap_admin_provisions_and_revokes_access_through_the_gateway()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true, includeFile: true, seedReader: false,
            logout: new BrowserFixture.DelayedLogout());
        var target = site.Home + "#/workspace?view=recent#activity";
        async Task<IPage> LoginAsync(IBrowserContext context, string name, string password)
        {
            var page = await context.NewPageAsync();
            page.SetDefaultTimeout(60000);
            await page.GotoAsync(target);
            await page.GetByLabel("用户名").FillAsync(name);
            await page.Locator("#password").FillAsync(password);
            await page.Locator("#password").PressAsync("Enter");
            return page;
        }

        await using var admin = await site.NewContextAsync();
        var console = await LoginAsync(admin, "admin", site.Settings["AdminPassword"]!);
        var replacement = "Z!" + Guid.NewGuid();
        await console.GetByLabel("新密码").FillAsync(replacement);
        await console.GetByLabel("新密码").PressAsync("Enter");
        var key = await console.Locator("#key").InnerTextAsync();
        await console.Locator("#otp").FillAsync(AdminLoginTests.Totp(key));
        await console.Locator("#otp").PressAsync("Enter");
        var recovery = await console.Locator("#recovery").InnerTextAsync();
        await console.GetByText("已保存，继续").ClickAsync();
        await console.WaitForURLAsync(target);
        var api = admin.APIRequest;
        var users = site.Home + "api/iam/users";
        var roles = site.Home + "api/iam/roles";
        var initial = (await (await api.GetAsync(users)).JsonAsync())!.Value;
        Assert.Equal(1, initial.GetProperty("total").GetInt32());

        async Task WriteAsync(string method, string url, object body)
        {
            var status = await console.EvaluateAsync<int>("""
                async ({method, url, body}) => (await fetch(url, {
                    method, headers: {'Content-Type':'application/json', 'X-Nexus-CSRF':'1'},
                    body: JSON.stringify(body)
                })).status
                """, new { method, url, body });
            Assert.Equal(204, status);
        }
        await WriteAsync("POST", users, new { userName = "alice", name = "Alice", password = site.Password });
        var listing = (await (await api.GetAsync(users + "?userName=alice")).JsonAsync())!.Value;
        var user = users + "/" + Assert.Single(listing.GetProperty("items").EnumerateArray()).GetProperty("id");
        await WriteAsync("POST", roles, new { name = "Entry", permissions = new[] { "IAM.Access", "File.Access" } });
        await WriteAsync("POST", roles, new { name = "Details", permissions = new[] { "File.Workbench" } });
        await WriteAsync("PUT", user + "/roles", new { roles = new[] { "Entry", "Details" } });

        await using var first = await site.NewContextAsync();
        var page = await LoginAsync(first, "alice", site.Password);
        await page.WaitForURLAsync(target);
        await Expect(page.Locator("#app")).ToContainTextAsync("Alice", new() { Timeout = 30000 });
        await Expect(page.GetByText("角色管理")).ToHaveCountAsync(0);
        Assert.Equal(403, (await first.APIRequest.GetAsync(roles)).Status);
        await page.GotoAsync(site.FileHome);
        var details = page.GetByText("查看工作台详情");
        await Expect(details).ToBeVisibleAsync(new() { Timeout = 30000 });
        Task<int> DetailsAsync() => page.EvaluateAsync<int>("async () => (await fetch('/bff/user/workbench')).status");
        Assert.Equal(200, await DetailsAsync());
        await WriteAsync("PUT", user + "/roles", new { roles = new[] { "Entry" } });
        Assert.Equal(403, await DetailsAsync());
        await page.ReloadAsync();
        await Expect(page.GetByText("退出所有应用")).ToBeVisibleAsync(new() { Timeout = 30000 });
        await Expect(details).ToHaveCountAsync(0);

        await using var second = await site.NewContextAsync();
        var other = await LoginAsync(second, "alice", site.Password);
        await other.WaitForURLAsync(target);
        Assert.Equal(200, await page.EvaluateAsync<int>("""
            async () => (await fetch('/bff/logout', {method: 'POST', headers: {'X-Nexus-CSRF': '1'}})).status
            """));
        Assert.Equal(401, (await first.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(200, (await second.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await WriteAsync("PUT", user + "/active", new { isActive = false });
        Assert.Equal(401, (await second.APIRequest.GetAsync(site.Home + "bff/user")).Status);

        var response = await api.GetAsync(site.Home + "api/iam/audit");
        var events = (await response.JsonAsync())!.Value.EnumerateArray().Select(row => row.GetProperty("action").GetString()).ToArray();
        foreach (var action in new[] { "PasswordChanged", "TotpEnrolled", "Success", "UserCreated", "RoleCreated",
                     "UserRolesChanged", "Logout", "UserDisabled" })
            Assert.Contains(action, events);
        var audit = await response.TextAsync();
        foreach (var secret in new[] { replacement, key, recovery, site.Password, site.Settings["AdminPassword"]!,
                     site.Settings["IAM:Secret"]!, site.Settings["File:Secret"]! })
            Assert.False(audit.Contains(secret, StringComparison.Ordinal));
    }
}
