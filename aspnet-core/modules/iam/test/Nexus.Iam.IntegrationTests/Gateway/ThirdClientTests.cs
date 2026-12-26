using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class ThirdClientTests
{
    public ThirdClientTests()
    {
    }

    [BrowserFact]
    public async Task Registered_desk_accepts_only_granted_users_and_preserves_the_deep_link()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true, logout: new BrowserFixture.DelayedLogout());
        string[] grants = ["IAM.Access", "IAM.Applications", "IAM.Clients", "IAM.Roles"];
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", grants));
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync("reader");
        await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await page.Locator("[type=submit]").ClickAsync();
        await Expect(page.Locator("#app")).ToContainTextAsync("reader", new() { Timeout = 60000 });

        var home = site.DeskHome;
        var api = site.Home + "api/iam/";
        var headers = new Dictionary<string, string> { ["Origin"] = site.Home.TrimEnd('/'), ["X-Nexus-CSRF"] = "1" };
        var application = new { code = "Desk", name = "服务台", home, enabled = true };
        Assert.Equal(204, (await context.APIRequest.PostAsync(api + "applications",
            new() { Headers = headers, DataObject = application })).Status);
        var client = new { clientId = "desk-one", name = "Desk Web", application = "Desk", enabled = true,
            callback = home + "bff/callback", logout = home, scope = "openid offline_access" };
        var registration = await context.APIRequest.PostAsync(api + "clients", new() { Headers = headers, DataObject = client });
        Assert.Equal(200, registration.Status);
        var secret = (await registration.JsonAsync())!.Value.GetProperty("secret").GetString()!;
        await site.StartDeskAsync(secret);
        var desk = await context.NewPageAsync();
        var link = home + "?queue=open#/tickets/42";
        await desk.GotoAsync(link);
        await Expect(desk.Locator("body")).ToContainTextAsync("403", new() { Timeout = 30000 });
        Assert.Equal(403, (await desk.ReloadAsync())!.Status);

        var roles = (await (await context.APIRequest.GetAsync(api + "roles")).JsonAsync())!.Value;
        var reader = roles.EnumerateArray().Single(r => r.GetProperty("name").GetString() == "Reader");
        var role = api + "roles/" + reader.GetProperty("id");
        var update = new { permissions = grants.Append("Desk.Access").ToArray() };
        Assert.Equal(403, (await context.APIRequest.PutAsync(role, new() { Headers = headers, DataObject = update })).Status);
        Assert.Equal(403, (await desk.ReloadAsync())!.Status);

        // Keep the applicant's session open while an independent administrator grants access.
        await using var administrator = await site.NewContextAsync();
        var approval = await administrator.NewPageAsync();
        approval.SetDefaultTimeout(60000);
        await approval.GotoAsync(site.Home);
        await approval.GetByLabel("用户名").FillAsync("admin");
        await approval.Locator("#password").FillAsync(site.Settings["AdminPassword"]!);
        await approval.Locator("#password").PressAsync("Enter");
        await approval.GetByLabel("新密码").FillAsync("Z!" + Guid.NewGuid());
        await approval.GetByLabel("新密码").PressAsync("Enter");
        await approval.WaitForURLAsync(site.Home + "#/workspace");
        Assert.Equal(204, (await administrator.APIRequest.PutAsync(role,
            new() { Headers = headers, DataObject = update })).Status);
        await desk.GotoAsync(link);
        await Expect(desk.Locator("output")).ToHaveTextAsync("reader · Desk.Access", new() { Timeout = 30000 });
        Assert.Equal(link, desk.Url);

        Assert.Equal(400, (await context.APIRequest.GetAsync(home.Replace("desk.test", "127.0.0.1") + "bff/login")).Status);
        Assert.Equal(404, await desk.EvaluateAsync<int>("async () => (await fetch('/api/unconfigured')).status"));
        var target = api + "clients/desk-one";
        var rotation = await context.APIRequest.PostAsync(target + "/rotate", new() { Headers = headers });
        Assert.Equal(200, rotation.Status);
        Assert.Equal(400, (await desk.GotoAsync(home + "bff/login"))!.Status);
        Assert.StartsWith(home + "bff/callback", desk.Url);
        Assert.Equal(200, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await site.StartDeskAsync((await rotation.JsonAsync())!.Value.GetProperty("secret").GetString()!);
        await desk.GotoAsync(link);
        await Expect(desk.Locator("output")).ToHaveTextAsync("reader · Desk.Access", new() { Timeout = 30000 });

        async Task SetEnabledAsync(bool enabled)
        {
            var result = await context.APIRequest.PutAsync(target, new()
            {
                Headers = headers, DataObject = client with { enabled = enabled }
            });
            Assert.Equal(204, result.Status);
        }
        await SetEnabledAsync(false);
        Assert.Equal(403, await desk.EvaluateAsync<int>("async () => (await fetch('/bff/user')).status"));
        Assert.Equal(200, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await SetEnabledAsync(true);
        await desk.GetByText("退出所有应用").ClickAsync();
        await Expect(desk.Locator("output")).ToHaveTextAsync("已退出", new() { Timeout = 30000 });
        Assert.Equal(401, await desk.EvaluateAsync<int>("async () => (await fetch('/bff/user')).status"));
        Assert.Equal(401, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
    }
}
