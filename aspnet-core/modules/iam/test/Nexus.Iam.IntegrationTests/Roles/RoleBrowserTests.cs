using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Roles;

public class RoleBrowserTests
{
    public RoleBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Access_only_hides_controls_and_grant_allows_edit_through_gateway()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home + "#/workspace");
        await page.GetByLabel("用户名").FillAsync("reader");
        var password = page.Locator("input[autocomplete=current-password]");
        await password.FillAsync(site.Password);
        await password.PressAsync("Enter");
        await Expect(page.Locator("#app")).ToContainTextAsync("reader", new() { Timeout = 30000 });
        await Expect(page.GetByText("角色管理")).ToHaveCountAsync(0);
        await Expect(page.GetByRole(AriaRole.Button, new() { Name = "新增角色" })).ToHaveCountAsync(0);
        Assert.Equal(403, (await context.APIRequest.GetAsync(site.Home + "api/iam/roles")).Status);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["IAM.Roles"]));
        await page.ReloadAsync();
        await page.GetByText("角色管理").First.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "新增角色" }).ClickAsync();
        await page.GetByPlaceholder("角色名称").FillAsync("BrowserViewer");
        await page.GetByText("File.Access", new() { Exact = true }).Last.ClickAsync();
        await page.Locator(".ant-modal .ant-btn-primary").ClickAsync();
        await Expect(page.GetByText("BrowserViewer")).ToBeVisibleAsync(new() { Timeout = 30000 });
        var own = page.Locator("tr").Filter(new() { HasText = "Reader" });
        await own.Locator("button.ant-btn-link").First.ClickAsync();
        var modal = page.Locator(".ant-modal:visible");
        await modal.GetByText("IAM.Users", new() { Exact = true }).ClickAsync();
        var denied = await page.RunAndWaitForResponseAsync(
            () => modal.Locator(".ant-btn-primary").ClickAsync(),
            response => response.Request.Method == "PUT" && response.Url.Contains("/api/iam/roles/"));
        Assert.Equal(403, denied.Status);
        await Expect(modal.GetByText("无权执行该操作")).ToBeVisibleAsync();
        await modal.Locator(".ant-modal-close").ClickAsync();
        await page.ReloadAsync();
        await Expect(own).ToContainTextAsync("IAM.Roles", new() { Timeout = 30000 });
        await Expect(own).Not.ToContainTextAsync("IAM.Users");
        Assert.Equal(403, (await context.APIRequest.GetAsync(site.Home + "api/iam/users")).Status);
        var revoked = await page.EvaluateAsync<int>("""
            async () => {
                const roles = await (await fetch('/api/iam/roles')).json();
                const reader = roles.find(role => role.name === 'Reader');
                const result = await fetch('/api/iam/roles/' + reader.id, {
                    method: 'PUT',
                    headers: { 'Content-Type': 'application/json', 'X-Nexus-CSRF': '1' },
                    body: JSON.stringify({ permissions: ['IAM.Access'] })
                });
                return result.status;
            }
            """);
        Assert.Equal(204, revoked);
        await page.GetByRole(AriaRole.Button, new() { Name = "新增角色" }).ClickAsync();
        await page.GetByPlaceholder("角色名称").FillAsync("Denied");
        await page.Locator(".ant-modal .ant-btn-primary").ClickAsync();
        await Expect(page.GetByText("无权执行该操作")).ToBeVisibleAsync(new() { Timeout = 30000 });
        await site.StopRedisAsync();
        Assert.Equal(503, (await context.APIRequest.GetAsync(site.Home + "api/iam/roles")).Status);
    }
}
