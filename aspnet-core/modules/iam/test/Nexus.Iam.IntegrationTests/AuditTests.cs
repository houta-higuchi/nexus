using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

public class AuditTests
{
    private const string Path = "/api/iam/audit";

    [Fact]
    public async Task Security_events_survive_revocation_until_configured_expiry()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Audit", "IAM.Roles");
        string[] actions = ["Logout", "SessionExpired", "AccountLocked", "PasswordChanged", "PasswordReset",
            "ForceLogout", "UserRolesChanged", "ClientUpdated", "AccessDenied", "AccountThrottled", "SourceThrottled"];
        await BootstrapTests.InspectAsync(fixture.Settings, async services =>
        {
            var audit = services.GetRequiredService<IdentitySecurityLogManager>();
            foreach (var action in actions)
                await audit.SaveAsync(new IdentitySecurityLogContext
                {
                    Identity = "Nexus", UserName = "reader", Action = action, ClientId = "File",
                    ExtraProperties = { ["Password"] = "secret-canary", ["Cookie"] = "cookie-canary",
                        ["Token"] = "token-canary", ["ClientSecret"] = "client-canary", ["Mfa"] = "mfa-canary" }
                });
        });
        await BootstrapTests.InspectAsync(fixture.Settings, async services =>
        {
            var records = await services.GetRequiredService<IIdentitySecurityLogRepository>().GetListAsync(maxResultCount: 100);
            Assert.DoesNotContain("canary", JsonSerializer.Serialize(records));
        });
        var roles = await api.GetFromJsonAsync<JsonElement[]>("/api/iam/roles");
        var id = roles!.Single(x => x.GetProperty("name").GetString() == "Reader").GetProperty("id").GetGuid();
        var change = await api.PutAsJsonAsync("/api/iam/roles/" + id, new { permissions = new[] { "IAM.Access" } });
        change.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync(Path)).StatusCode);
        await fixture.GrantAsync("IAM.Audit");
        async Task VerifyAsync()
        {
            var result = await api.GetStringAsync(Path);
            foreach (var row in JsonDocument.Parse(result).RootElement.EnumerateArray())
                Assert.True(row.GetProperty("time").GetDateTime() > DateTime.UtcNow.AddDays(-1),
                    row.GetProperty("action") + " " + row.GetProperty("time"));
            Assert.DoesNotContain("canary", result);
            foreach (var action in actions) Assert.Contains(action, result);
            Assert.Contains("RolePermissionsChanged", result);
        }
        await VerifyAsync();
        async Task SweepAsync(int days) => await BootstrapTests.InspectAsync(fixture.Settings, async services =>
            await services.GetRequiredService<Nexus.Iam.SecurityHistory>().PurgeAsync(DateTime.UtcNow.AddDays(days), default));
        await SweepAsync(89);
        await VerifyAsync();
        await SweepAsync(91);
        Assert.Empty((await api.GetFromJsonAsync<JsonElement[]>(Path))!);
        using var second = (await fixture.LoginAsync()).Api;
        fixture.Settings["Audit:RetentionDays"] = "7";
        await SweepAsync(6);
        Assert.NotEmpty((await second.GetFromJsonAsync<JsonElement[]>(Path))!);
        await SweepAsync(8);
        Assert.Empty((await second.GetFromJsonAsync<JsonElement[]>(Path))!);
    }

    [BrowserFact]
    public async Task Personal_history_hides_failure_reason_and_management_can_trace_the_request()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync(includeApi: true);
        await using var context = await site.NewContextAsync();
        var page = await context.NewPageAsync();
        page.SetDefaultTimeout(60000);
        var root = site.Settings["Issuer"];
        Assert.Equal(401, (await context.APIRequest.GetAsync(root + "auth/profile/logins")).Status);
        await page.GotoAsync(site.Home);
        await page.GetByLabel("用户名").FillAsync("reader");
        var password = page.Locator("input[autocomplete=current-password]");
        await password.FillAsync("not-a-password-canary");
        var failed = await page.RunAndWaitForResponseAsync(() => password.PressAsync("Enter"),
            response => response.Url.EndsWith("/auth/login"));
        Assert.Equal(401, failed.Status);
        var id = failed.Headers["x-correlation-id"];
        await password.FillAsync(site.Password);
        await password.PressAsync("Enter");
        await page.WaitForURLAsync(site.Home + "#/workspace");
        const string file = "connect/authorize?response_type=code&scope=openid%20offline_access&state=abc&nonce=test&code_challenge_method=S256&code_challenge=E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM&client_id=file-web&redirect_uri=";
        var denial = await context.APIRequest.GetAsync(root + file + Uri.EscapeDataString(site.FileHome + "bff/callback"));
        Assert.Equal(403, denial.Status);
        await page.GotoAsync(root + "profile");
        await page.GetByText("近期登录").WaitForAsync();
        await page.GetByText("失败", new() { Exact = true }).First.WaitForAsync();
        var personal = await context.APIRequest.GetAsync(root + "auth/profile/logins?userName=admin");
        var json = await personal.TextAsync();
        Assert.DoesNotContain("BadPassword", json);
        Assert.DoesNotContain("admin", json);
        Assert.DoesNotContain("AccessDenied", json);
        Assert.Equal(3, JsonDocument.Parse(json).RootElement.GetArrayLength());
        await BootstrapTests.InspectAsync(site.Settings, services =>
            services.GetRequiredService<IPermissionDataSeeder>().SeedAsync("R", "Reader", ["IAM.Audit"]));
        await page.GotoAsync(site.Home + "#/audit");
        await page.GetByText("BadPassword", new() { Exact = true }).WaitForAsync();
        await page.GetByText("AccessDenied", new() { Exact = true }).WaitForAsync();
        await page.GetByPlaceholder("关联请求 ID").FillAsync(id);
        await page.GetByPlaceholder("关联请求 ID").PressAsync("Enter");
        await Assertions.Expect(page.Locator(".ant-table-row")).ToHaveCountAsync(1);
        var rows = await context.APIRequest.GetAsync(site.Home + "api/iam/audit?requestId=" + id);
        var data = await rows.TextAsync();
        Assert.DoesNotContain("not-a-password-canary", data);
        var row = Assert.Single(JsonDocument.Parse(data).RootElement.EnumerateArray());
        Assert.Equal("Chrome", row.GetProperty("device").GetString());
        Assert.False(string.IsNullOrEmpty(row.GetProperty("ip").GetString()));
        Assert.Equal("失败", row.GetProperty("result").GetString());
    }

    [Fact]
    public async Task Audit_requires_current_grant_and_correlates_login_without_credentials()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        Assert.Equal(HttpStatusCode.Forbidden, (await api.GetAsync(Path)).StatusCode);
        await fixture.GrantAsync("IAM.Audit");
        var rows = await api.GetFromJsonAsync<JsonElement[]>(Path);
        var login = Assert.Single(rows!, x => x.GetProperty("action").GetString() == "Success");
        Assert.Equal("reader", login.GetProperty("target").GetString());
        Assert.NotEqual(Guid.Empty, login.GetProperty("actorId").GetGuid());
        Assert.Equal("IAM", login.GetProperty("application").GetString());
        Assert.True(login.GetProperty("time").GetDateTime() <= DateTime.UtcNow);
        var id = login.GetProperty("requestId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(id));
        Assert.Single((await api.GetFromJsonAsync<JsonElement[]>(Path + "?requestId=" + id))!);
        Assert.Empty((await api.GetFromJsonAsync<JsonElement[]>(Path + "?requestId=missing"))!);
    }
}
