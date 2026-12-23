using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Playwright;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Users;
using Nexus.TestBase.Fixtures;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;
using Volo.Abp.Security.Claims;
using Volo.Abp.PermissionManagement;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Auditing;

public class AuditTests
{
    public AuditTests()
    {
    }

    private const string Path = "/api/iam/audit";

    [Fact]
    public async Task Personal_login_history_is_only_available_to_the_owner_even_for_an_auditor()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var reader = (await services.Users.FindByNameAsync("reader"))!;
            var admin = (await services.Users.FindByNameAsync("admin"))!;
            IDisposable As(Guid id) => services.Principals.Change(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, id.ToString())], "Test")));

            using (As(reader.Id))
            {
                var login = Assert.Single(await services.History.RecentAsync(reader.Id, default));
                Assert.Equal("成功", login.Result);
                await Assert.ThrowsAsync<AbpAuthorizationException>(() => services.History.ListAsync(null, 1, default));
            }
            using (As(admin.Id))
            {
                Assert.Contains(await services.History.ListAsync(null, 1, default), row => row.ActorId == reader.Id);
                await Assert.ThrowsAsync<AbpAuthorizationException>(() => services.History.RecentAsync(reader.Id, default));
            }
            await Assert.ThrowsAsync<AbpAuthorizationException>(() => services.History.RecentAsync(reader.Id, default));
        });
    }

    [Fact]
    public async Task Password_is_excluded_from_application_and_security_auditsAsync()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        await fixture.GrantAsync("IAM.Users");
        var secret = "Canary!" + Guid.NewGuid();
        await ModuleFixture.RunAsync<NexusIamIntegrationTestsModule>(async services =>
        {
            var admin = ActivatorUtilities.CreateInstance<ManagementFixture>(services);
            var reader = (await admin.Users.FindByNameAsync("reader"))!;
            using var actor = admin.Principals.Change(new ClaimsPrincipal(
                new ClaimsIdentity([new Claim(AbpClaimTypes.UserId, reader.Id.ToString())], "Test")));
            var auditing = services.GetRequiredService<IAuditingManager>();
            using var audit = auditing.BeginScope();
            await admin.UserService.CreateAsync(new CreateUserInput("canary", "Sample", null, null, secret));
            await admin.UserService.GetListAsync(null, 1, 20);
            var actions = auditing.Current!.Log.Actions;
            Assert.Contains(actions, action => action.MethodName == nameof(IUserAppService.GetListAsync));
            Assert.DoesNotContain(actions, action => action.Parameters?.Contains(secret) == true);
        }, fixture.Settings);
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var logs = await services.Logs.GetListAsync();
            Assert.Contains(logs, record => record.UserName == "canary");
            Assert.DoesNotContain(secret, JsonSerializer.Serialize(logs));
        });
    }

    [Fact]
    public async Task Security_events_survive_revocation_until_configured_expiry()
    {
        await using var fixture = new AdminFixture();
        await fixture.StartAsync();
        using var api = (await fixture.LoginAsync()).Api;
        await fixture.GrantAsync("IAM.Audit", "IAM.Roles");
        string[] actions = ["Logout", "SessionExpired", "AccountLocked", "PasswordChanged", "PasswordReset",
            "ForceLogout", "UserRolesChanged", "ClientUpdated", "AccessDenied", "AccountThrottled", "SourceThrottled"];
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var audit = services.LogManager;
            foreach (var action in actions)
                await audit.SaveAsync(new IdentitySecurityLogContext
                {
                    Identity = "Nexus", UserName = "reader", Action = action, ClientId = "File",
                    ExtraProperties = { ["Password"] = "secret-canary", ["Cookie"] = "cookie-canary",
                        ["Token"] = "token-canary", ["ClientSecret"] = "client-canary", ["Mfa"] = "mfa-canary" }
                });
        });
        await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
        {
            var records = await services.Logs.GetListAsync(maxResultCount: 100);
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
        async Task SweepAsync(int days) => await Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
            await services.History.PurgeAsync(DateTime.UtcNow.AddDays(days), default));
        await SweepAsync(89);
        await VerifyAsync();
        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            Inspection.RunAsync<AuditFixture>(fixture.Settings, async services =>
            {
                await services.History.PurgeAsync(DateTime.UtcNow.AddDays(91), default);
                throw new OperationCanceledException();
            }));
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
        await Inspection.RunAsync<IdentityFixture>(site.Settings, services =>
            services.Permissions.SeedAsync("R", "Reader", ["IAM.Audit"]));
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
