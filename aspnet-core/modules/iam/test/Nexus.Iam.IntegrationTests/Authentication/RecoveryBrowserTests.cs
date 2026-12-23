using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Volo.Abp.PermissionManagement;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Authentication;

public class RecoveryBrowserTests
{
    public RecoveryBrowserTests()
    {
    }

    [BrowserFact]
    public async Task User_can_find_recovery_help_and_administrator_can_reset_credentials()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["IAM.Users"]));
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        await page.GotoAsync(site.Home + "#/users");
        await Expect(page.GetByText("忘记密码？请联系管理员。")).ToBeVisibleAsync(new() { Timeout = 60000 });
        await page.GetByLabel("用户名").FillAsync("reader");
        await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await page.Locator("[type=submit]").ClickAsync();
        var row = page.Locator("tr").Filter(new() { HasText = "admin" }).First;
        await row.GetByText("重置密码").ClickAsync();
        var dialog = page.GetByRole(AriaRole.Dialog);
        await dialog.GetByPlaceholder("临时密码，15 至 128 位").FillAsync("Temp!" + Guid.NewGuid());
        var response = await page.RunAndWaitForResponseAsync(
            () => dialog.GetByRole(AriaRole.Button, new() { NameRegex = new(@"^重\s*置$") }).ClickAsync(),
            r => r.Url.EndsWith("/password", StringComparison.Ordinal));
        Assert.Equal(204, response.Status);
    }
}
