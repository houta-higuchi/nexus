using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.TestBase.Timing;
using Volo.Abp.Identity;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Profile;

public class ProfileTests
{
    public ProfileTests()
    {
    }

    internal static async Task<IPage> EnterAsync(BrowserFixture site)
    {
        var page = await (await site.NewContextAsync()).NewPageAsync();
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync("reader");
        await page.Locator("input[autocomplete=current-password]").FillAsync(site.Password);
        await page.Locator("[type=submit]").ClickAsync();
        await page.WaitForURLAsync(site.Home + "#/workspace");
        return page;
    }

    [BrowserFact]
    public async Task Only_the_owner_can_save_a_unique_profile()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync();
        var root = site.Settings["Issuer"];
        var anonymous = await site.NewContextAsync();
        Assert.Equal(401, (await anonymous.APIRequest.GetAsync(root + "auth/profile")).Status);
        var page = await EnterAsync(site);
        await page.GotoAsync(root + "profile");
        var email = page.GetByLabel("邮箱");
        await Assertions.Expect(email).ToHaveValueAsync("reader@example.org");
        await page.GetByLabel("姓名").FillAsync("李明");
        await email.FillAsync("ADMIN@example.invalid");
        await page.GetByLabel("手机号").FillAsync("13912345678");
        var save = page.GetByText("保存资料");
        await save.ClickAsync();
        await page.GetByText("邮箱或手机号已被使用").WaitForAsync();
        await email.FillAsync("");
        await save.ClickAsync();
        await page.GetByText("资料已保存").WaitForAsync();
        await page.ReloadAsync();
        await Assertions.Expect(page.GetByLabel("姓名")).ToHaveValueAsync("李明");
        await Assertions.Expect(email).ToHaveValueAsync("");
        await Assertions.Expect(page.GetByLabel("手机号")).ToHaveValueAsync("13912345678");
        var api = page.Context.APIRequest;
        var url = root + "auth/profile";
        var data = await (await api.GetAsync(url)).TextAsync();
        Assert.DoesNotContain("password", data, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("nexus.invalid", data);
        Assert.Equal(400, (await api.PostAsync(url, new() { DataObject = new { name = "other" } })).Status);
        var token = JsonDocument.Parse(data).RootElement.GetProperty("csrfToken").GetString()!;
        async Task<int> Save(object body) => (await api.PostAsync(url, new()
        {
            Headers = new Dictionary<string, string> { ["X-CSRF-TOKEN"] = token }, DataObject = body
        })).Status;
        await Inspection.RunAsync<AuditFixture>(site.Settings, async services =>
        {
            var users = services.Users;
            var admin = (await users.FindByNameAsync("admin"))!;
            admin.SetPhoneNumber("13811112222", false);
            Assert.True((await users.UpdateAsync(admin)).Succeeded);
            var logs = await services.Logs.GetListAsync();
            Assert.Contains(logs, x => x.Action == "ProfileUpdated" && x.UserName == "reader" && x.UserId.HasValue);
        });
        Assert.Equal(409, await Save(new { name = "other", phoneNumber = "13811112222" }));
        Assert.Equal(400, await Save(new { name = " " }));
        Assert.Equal(400, await Save(new { userName = "admin", id = Guid.NewGuid(), name = "other" }));
        Assert.Equal(400, await Save(new { name = "other", email = "bad" }));
        Assert.Equal(400, await Save(new { name = "other", phoneNumber = "bad" }));
        Assert.Equal(200, await Save(new { name = "李明", email = "new@example.org" }));
        await page.ReloadAsync();
        await Assertions.Expect(email).ToHaveValueAsync("new@example.org");
        await Assertions.Expect(page.GetByLabel("手机号")).ToHaveValueAsync("");
    }

    [BrowserFact]
    public async Task Password_change_preserves_only_the_current_session_and_audits_without_secrets()
    {
        var clock = new TestClock();
        await using var site = new BrowserFixture();
        await site.StartAsync(clock);
        var current = await EnterAsync(site);
        var other = await EnterAsync(site);
        var root = site.Settings["Issuer"];
        await current.GotoAsync(root + "profile");
        var api = current.Context.APIRequest;
        var data = await (await api.GetAsync(root + "auth/profile")).TextAsync();
        var token = JsonDocument.Parse(data).RootElement.GetProperty("csrfToken").GetString()!;
        var url = root + "auth/profile/password";
        const string lower = "winter dawn dew";
        var upper = string.Concat(Enumerable.Repeat("pale maple leaf ", 7)) + "azure green tree";
        Assert.Equal(15, lower.Length);
        Assert.Equal(128, upper.Length);
        async Task<int> Change(string password, string newPassword, bool csrf = true)
        {
            var response = await api.PostAsync(url, new()
            {
                Headers = csrf ? new Dictionary<string, string> { ["X-CSRF-TOKEN"] = token } : null,
                DataObject = new { password, newPassword }
            });
            var payload = await response.TextAsync();
            Assert.DoesNotContain(password, payload);
            Assert.DoesNotContain(newPassword, payload);
            return response.Status;
        }
        Assert.Equal(400, await Change(site.Password, lower, false));
        Assert.Equal(400, await Change("incorrect", lower));
        foreach (var invalid in new[] { lower[..14], upper + "x", "password123456789", site.Password })
            Assert.Equal(400, await Change(site.Password, invalid));
        async Task<int> Access(IPage page) => (await page.Context.APIRequest.GetAsync(site.Home + "bff/user")).Status;
        Assert.Equal(200, await Access(other));
        await current.GetByLabel("当前密码").FillAsync(site.Password);
        await current.GetByLabel("新密码").FillAsync(lower);
        await current.GetByText("修改密码", new() { Exact = true }).ClickAsync();
        await current.GetByText("密码已修改，其他设备已退出").WaitForAsync();
        await Assertions.Expect(current.GetByLabel("新密码")).ToHaveValueAsync("");
        Assert.Equal(401, (await other.Context.APIRequest.GetAsync(root + "auth/profile")).Status);
        Assert.Equal(200, await Access(current));
        clock.Elapsed = TimeSpan.FromMinutes(16);
        Assert.Equal(401, await Access(other));
        Assert.Equal(200, await Access(current));
        Assert.Equal(400, await Change(site.Password, upper));
        Assert.Equal(204, await Change(lower, upper));
        await Inspection.RunAsync<AuditFixture>(site.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Equal(2, logs.Count(x => x.Action == "PasswordChanged" && x.ClientId == "SSO" &&
                x.UserName == "reader" && x.UserId.HasValue));
            foreach (var secret in new[] { site.Password, lower, upper, "incorrect" })
                Assert.DoesNotContain(secret, JsonSerializer.Serialize(logs));
        });
    }
}
