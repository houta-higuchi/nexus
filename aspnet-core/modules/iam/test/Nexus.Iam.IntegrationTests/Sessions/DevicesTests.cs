using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.IntegrationTests.Profile;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class DevicesTests
{
    public DevicesTests()
    {
    }

    [BrowserFact]
    public async Task Only_other_devices_owned_by_the_user_can_be_ended()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync();
        var current = await ProfileTests.EnterAsync(site);
        var other = await ProfileTests.EnterAsync(site);
        var root = site.Settings["Issuer"];
        var api = current.Context.APIRequest;
        var url = root + "auth/profile/devices";
        Assert.Equal(200, (await api.GetAsync(url)).Status);
        var foreign = Guid.Empty;
        await Inspection.RunAsync<IdentityFixture>(site.Settings, async services =>
        {
            var admin = await services.Users.FindByNameAsync("admin");
            foreign = await services.Sessions.CreateAsync(admin!.Id);
        });
        var list = (await (await api.GetAsync(url)).JsonAsync())!.Value.GetProperty("items");
        Assert.Equal(2, list.GetArrayLength());
        var own = Assert.Single(list.EnumerateArray(), x => x.GetProperty("current").GetBoolean());
        Assert.Contains("Chrome", own.GetProperty("device").GetString());
        var csrf = (await (await api.GetAsync(root + "auth/profile")).JsonAsync())!.Value.GetProperty("csrfToken").GetString()!;
        async Task<int> End(Guid id) => (await api.PostAsync($"{url}/{id}/logout", new()
        {
            Headers = new Dictionary<string, string> { ["X-CSRF-TOKEN"] = csrf }
        })).Status;
        Assert.Equal(400, (await api.PostAsync($"{url}/{foreign}/logout")).Status);
        Assert.Equal(404, await End(foreign));
        Assert.Equal(404, await End(own.GetProperty("id").GetGuid()));
        await current.GotoAsync(root + "profile");
        await current.GetByText("当前设备").WaitForAsync();
        await current.GetByText("退出此设备").ClickAsync();
        await Assertions.Expect(current.GetByText("退出此设备")).ToHaveCountAsync(0);
        Assert.Equal(401, (await other.Context.APIRequest.GetAsync(url)).Status);
        Assert.Equal(401, (await other.Context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(200, (await api.GetAsync(site.Home + "bff/user")).Status);
        var retained = await ProfileTests.EnterAsync(site);
        Assert.Equal(400, (await api.PostAsync(root + "auth/logout")).Status);
        Assert.Equal(204, (await api.PostAsync(root + "auth/logout", new()
        {
            Headers = new Dictionary<string, string> { ["X-CSRF-TOKEN"] = csrf }
        })).Status);
        Assert.Equal(401, (await api.GetAsync(url)).Status);
        Assert.Equal(401, (await api.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(200, (await retained.Context.APIRequest.GetAsync(url)).Status);
    }
}
