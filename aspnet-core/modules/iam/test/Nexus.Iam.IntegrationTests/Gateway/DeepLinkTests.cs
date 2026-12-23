using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Xunit;
using static Microsoft.Playwright.Assertions;

namespace Nexus.Iam.IntegrationTests.Gateway;

public class DeepLinkTests
{
    public DeepLinkTests()
    {
    }

    [BrowserFact]
    public async Task Reader_returns_to_the_requested_workspace()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync();
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        var target = site.Home + "#/workspace?view=recent#activity";
        var exposed = false;
        string? callback = null;
        page.Request += (_, request) =>
        {
            exposed |= new[] { "access_token=", "id_token=", "refresh_token=", "sso_token=" }
                .Any(key => request.Url.Contains(key, StringComparison.OrdinalIgnoreCase));
            if (request.Url.StartsWith(site.Home + "bff/callback?")) callback = request.Url;
        };
        Assert.Equal(400, (await context.APIRequest.GetAsync(site.Home + "bff/login?returnUrl=https://outside.invalid/")).Status);
        await page.GotoAsync(target);
        await Expect(page.GetByRole(AriaRole.Heading, new() { Name = "IAM" })).ToBeVisibleAsync(new() { Timeout = 45000 });
        await Expect(page.GetByAltText("应用图标")).ToHaveJSPropertyAsync("complete", true);
        Assert.True(await page.GetByAltText("应用图标").EvaluateAsync<bool>("el => el.naturalWidth > 0"));
        await Expect(page.Locator("body")).Not.ToContainTextAsync("Mock");
        var header = page.Locator("header");
        var form = page.Locator("form");
        var brand = (await header.BoundingBoxAsync())!;
        Assert.True(brand.X + brand.Width <= (await form.BoundingBoxAsync())!.X);
        await page.SetViewportSizeAsync(390, 844);
        brand = (await header.BoundingBoxAsync())!;
        Assert.True(brand.Y + brand.Height <= (await form.BoundingBoxAsync())!.Y);

        var user = page.GetByLabel("用户名");
        await Expect(user).ToHaveAttributeAsync("autocomplete", "username");
        await user.FillAsync("reader");
        var password = page.Locator("input[autocomplete=current-password]");
        await Expect(password).ToHaveAttributeAsync("type", "password");
        await page.GetByText("显示").ClickAsync();
        await Expect(password).ToHaveAttributeAsync("type", "text");
        await page.GetByText("隐藏").ClickAsync();
        await page.EvaluateAsync("s => navigator.clipboard.writeText(s)", site.Password);
        await password.PressAsync("ControlOrMeta+v");
        Assert.True(await password.InputValueAsync() == site.Password);

        var attempts = 0;
        var first = new TaskCompletionSource();
        await page.RouteAsync("**/auth/login", async route =>
        {
            if (++attempts == 1)
            {
                await first.Task;
                await route.FulfillAsync(new() { Status = 503 });
            }
            else await route.ContinueAsync();
        });
        await password.PressAsync("Enter");
        await Expect(page.Locator("[type=submit]")).ToBeDisabledAsync();
        await password.PressAsync("Enter");
        first.SetResult();
        await Expect(page.GetByRole(AriaRole.Alert)).ToHaveTextAsync("认证服务暂不可用，请重试");
        Assert.Equal(1, attempts);
        await password.PressAsync("Enter");
        await page.WaitForURLAsync(target);
        await Expect(page.Locator("#app")).ToContainTextAsync("reader", new() { Timeout = 15000 });
        Assert.Equal(target, page.Url);
        Assert.False(exposed);
        Assert.False(await page.EvaluateAsync<bool>("() => /eyJ[\\w-]+\\.eyJ/.test(JSON.stringify([localStorage, sessionStorage]))"));
        var cookie = Assert.Single(await context.CookiesAsync(new[] { site.Home }));
        Assert.True(cookie.HttpOnly && cookie.Secure && cookie.SameSite == SameSiteAttribute.Lax);
        Assert.Equal("127.0.0.1", cookie.Domain);
        var auth = Assert.Single(await context.CookiesAsync(new[] { site.Settings["Issuer"]! }),
            c => c.Name == "__Host-Nexus.Auth");
        Assert.True(auth.HttpOnly && auth.Secure && auth.SameSite == SameSiteAttribute.Lax);
        Assert.NotNull(callback);
        Assert.Equal(400, (await context.APIRequest.GetAsync(callback)).Status);
        Assert.Equal(403, (await context.APIRequest.PostAsync(site.Home + "bff/logout")).Status);
        await page.GotoAsync(site.Home + "bff/login");
        await page.WaitForURLAsync(site.Home + "#/workspace");
        Assert.Equal(200, await page.EvaluateAsync<int>(
            "async () => (await fetch('/bff/logout',{method:'POST',headers:{'X-Nexus-CSRF':'1'}})).status"));
        Assert.Equal(401, (await context.APIRequest.GetAsync(site.Home + "bff/user")).Status);
    }
}
