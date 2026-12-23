using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class OnlineBrowserTests
{
    public OnlineBrowserTests()
    {
    }

    [BrowserFact]
    public async Task Administrator_can_list_and_end_all_sessions_from_user_management()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["IAM.Sessions", "IAM.Users"]));
        var page = await ProfileTests.EnterAsync(site);
        await page.GetByText("在线会话").First.ClickAsync();
        await page.Locator("tr").GetByText("reader").WaitForAsync();
        await page.GetByText("用户管理").First.ClickAsync();
        await page.Locator("tr").Filter(new() { HasText = "reader" }).GetByText("强制下线").ClickAsync();
        var response = await page.RunAndWaitForResponseAsync(
            () => page.Locator(".ant-popconfirm .ant-btn-primary").ClickAsync(),
            r => r.Url.EndsWith("/force-logout"));
        Assert.Equal(204, response.Status);
        Assert.Equal(401, (await page.Context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
    }
}
