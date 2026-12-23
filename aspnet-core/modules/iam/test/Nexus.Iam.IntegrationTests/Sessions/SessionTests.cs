using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Sessions;

public class SessionTests
{
    public SessionTests()
    {
    }

    [BrowserFact]
    public async Task Both_gateways_renew_for_active_users_and_reject_at_the_absolute_deadline()
    {
        var clock = new TestClock();
        await using var site = new BrowserFixture();
        await site.StartAsync(clock);
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync("reader");
        await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await page.Locator("[type=submit]").ClickAsync();
        await page.WaitForURLAsync(site.Home + "#/workspace");
        var cookie = Assert.Single(await context.CookiesAsync(new[] { site.Home }));
        Assert.Equal(-1, cookie.Expires);
        var replica = site.Replica!;
        replica.DefaultRequestHeaders.Add("Cookie", cookie.Name + "=" + cookie.Value);
        async Task<int> CheckReplica() => (int)(await replica.GetAsync("bff/user")).StatusCode;
        async Task<int> CheckPrimary() => (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status;
        Assert.Equal(200, await CheckPrimary());
        Assert.Equal(200, await CheckReplica());
        clock.Elapsed = TimeSpan.FromMinutes(16);
        Assert.All(await Task.WhenAll(CheckPrimary(), CheckReplica()), status => Assert.Equal(200, status));
        var response = await page.RunAndWaitForResponseAsync(() => page.Keyboard.PressAsync("Shift"),
            r => r.Url == site.Home + "bff/activity");
        Assert.Equal(204, response.Status);
        for (var minute = 40; minute < 480; minute += 25)
        {
            clock.Elapsed = TimeSpan.FromMinutes(minute);
            Assert.Equal(204, await page.EvaluateAsync<int>(
                "async () => (await fetch('/bff/activity',{method:'POST',headers:{'X-Nexus-CSRF':'1'}})).status"));
        }
        clock.Elapsed = TimeSpan.FromMinutes(479);
        Assert.Equal(200, await CheckReplica());
        clock.Elapsed = TimeSpan.FromMinutes(480);
        Assert.All(await Task.WhenAll(CheckPrimary(), CheckReplica()), status => Assert.Equal(401, status));
        await page.GotoAsync(site.Home + "bff/login");
        await page.GetByLabel("用户名").WaitForAsync();
        Assert.StartsWith(site.Settings["Issuer"] + "login?", page.Url);
    }
}
