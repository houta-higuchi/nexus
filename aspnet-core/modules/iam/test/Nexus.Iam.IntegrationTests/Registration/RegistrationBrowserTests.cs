using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Registration;

public class RegistrationBrowserTests
{
    public RegistrationBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Administrator_registers_application_and_dismisses_one_time_client_secret()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions
                .SeedAsync("R", "Reader", ["IAM.Applications", "IAM.Clients"]));
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home + "#/workspace");
        await page.GetByLabel("用户名").FillAsync("reader");
        var password = page.Locator("input[autocomplete=current-password]");
        await password.FillAsync(site.Password);
        await password.PressAsync("Enter");
        await page.GetByText("业务应用").First.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "新增应用" }).ClickAsync();
        var modal = page.Locator(".ant-modal:visible");
        var inputs = modal.Locator("input");
        await inputs.Nth(0).FillAsync("Desk");
        await inputs.Nth(1).FillAsync("https://desk.example.org/");
        await inputs.Nth(3).FillAsync("服务台");
        await modal.Locator(".ant-btn-primary").ClickAsync();
        await Expect(page.GetByText("服务台")).ToBeVisibleAsync();
        await page.GetByText("OAuth 客户端").First.ClickAsync();
        await page.GetByRole(AriaRole.Button, new() { Name = "新增客户端" }).ClickAsync();
        await inputs.Nth(0).FillAsync("desk-web");
        await inputs.Nth(1).FillAsync("Desk");
        await inputs.Nth(2).FillAsync("https://desk.example.org/bff/callback");
        await inputs.Nth(3).FillAsync("https://desk.example.org/");
        await inputs.Nth(4).FillAsync("Desk Web");
        await modal.Locator(".ant-btn-primary").ClickAsync();
        var secretDialog = modal.Filter(new() { HasText = "请将密钥保存到安全位置" });
        await Expect(secretDialog).ToBeVisibleAsync();
        await Expect(modal.Filter(new() { HasText = "新增客户端" })).ToBeHiddenAsync();
        var secret = await secretDialog.Locator("code").InnerTextAsync();
        Assert.False(string.IsNullOrWhiteSpace(secret));
        await secretDialog.Locator(".ant-modal-close").ClickAsync();
        await Expect(secretDialog).ToBeHiddenAsync();
        await Expect(page.Locator(".ant-modal code")).ToHaveCountAsync(0);
        await page.ReloadAsync();
        await Expect(page.GetByText("desk-web")).ToBeVisibleAsync(new() { Timeout = 30000 });
        Assert.DoesNotContain(secret, await page.ContentAsync());
    }
}
