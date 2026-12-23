using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using AuthHost = Nexus.AuthServer.AuthServer;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;

namespace Nexus.Iam.IntegrationTests.Authentication;

public class AdminLoginTests
{
    public AdminLoginTests()
    {
    }

    [Fact]
    public async Task Admin_must_replace_bootstrap_password_before_password_login()
    {
        await using var environment = new TestEnvironment();
        var settings = environment.Settings;
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await environment.StartPostgreSqlAsync(config => DbBootstrap.RunAsync(config));
        var app = await AuthHost.CreateAsync(["--environment=Testing"], settings,
            web => web.UseTestServer().ConfigureServices(services => services.AddScoped<RollbackProbe>()));
        app.MapPost("/test/rollback", (RollbackProbe handler, CancellationToken ct) => handler.RunAsync(ct));
        await environment.StartHostAsync(app);
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["Issuer"]!);
        var external = Guid.NewGuid().ToString("N");
        client.DefaultRequestHeaders.Add("X-Correlation-Id", external);
        using var failure = await client.PostAsync("/test/rollback", null);
        Assert.Equal(500, (int)failure.StatusCode);
        Assert.Empty(await failure.Content.ReadAsStringAsync());
        var requestId = Assert.Single(failure.Headers.GetValues("X-Correlation-Id"));
        Assert.NotEqual(external, requestId);
        await Inspection.RunAsync<AuditFixture>(settings, async services =>
        {
            var db = await services.Contexts.GetDbContextAsync();
            Assert.False(await db.Applications.AnyAsync(x => x.Code == "Probe"));
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            Assert.Equal(requestId, Assert.Single(logs, x => x.Action == "RollbackProbe").CorrelationId);
        });
        var context = await client.GetAsync("/auth/context");
        client.DefaultRequestHeaders.Add("Cookie", context.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());

        var password = settings["AdminPassword"]!;
        async Task<JsonElement> Challenge(string? newPassword = null)
        {
            var result = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password, newPassword });
            Assert.Equal(409, (int)result.StatusCode);
            Assert.False(result.Headers.Contains("Set-Cookie"));
            return await result.Content.ReadFromJsonAsync<JsonElement>();
        }
        foreach (var invalid in new[] { null, password, "123456789012345", "password123456789", "fourteenletter", new string('x', 129) })
        {
            var challenge = await Challenge(invalid);
            Assert.Equal("password", challenge.GetProperty("step").GetString());
            Assert.False(challenge.TryGetProperty("key", out _));
        }
        const string next = "quietforestpath";
        async Task Login(string? newPassword = null)
        {
            var result = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password, newPassword });
            Assert.Equal(200, (int)result.StatusCode);
            Assert.True(result.Headers.Contains("Set-Cookie"));
            var body = await result.Content.ReadFromJsonAsync<JsonElement>();
            Assert.Equal("/", body.GetProperty("redirectUri").GetString());
            Assert.False(body.TryGetProperty("recoveryCode", out _));
        }
        await Login(next);
        password = next;
        await Inspection.RunAsync<IdentityFixture>(settings, async services =>
        {
            var db = await services.Contexts
                .GetDbContextAsync();
            db.Remove(db.Set<Volo.Abp.PermissionManagement.PermissionGrant>().Single(x => x.Name == "IAM.Access"));
        });
        var denied = await client.PostAsJsonAsync("/auth/login", new
        {
            userName = "admin", password = next,
            returnUrl = "/connect/authorize?client_id=iam-web&redirect_uri=https://iam.example.org/bff/callback"
        });
        Assert.Equal(403, (int)denied.StatusCode);
        await Login();
        settings["RecoveryPassword"] = "Z!" + Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            DbBootstrap.RunAsync(settings, ["recover-admin", "reader"]));
        await DbBootstrap.RunAsync(settings, ["recover-admin", "admin"]);
        var oldLogin = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password = next });
        Assert.Equal(401, (int)oldLogin.StatusCode);
        password = settings["RecoveryPassword"]!;
        Assert.Equal("password", (await Challenge()).GetProperty("step").GetString());
        await Login("river pine leaves");
        await Inspection.RunAsync<AuditFixture>(settings, async services =>
        {
            var logs = await services.Logs.GetListAsync(maxResultCount: 100);
            var action = Assert.Single(logs, x => x.Action == "OfflineAdminRecovery");
            Assert.Equal(Environment.UserName, action.UserName);
            Assert.True(action.ExtraProperties.ContainsKey("TargetId"));
            Assert.True(JsonSerializer.Serialize(logs).IndexOf(password, StringComparison.Ordinal) < 0);
        });
    }

    [BrowserFact]
    public async Task Administrator_enters_IAM_with_password_alone_after_first_change()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync();
        var password = new string('p', 110) + " green maple trees";
        Assert.Equal(128, password.Length);
        foreach (var first in new[] { true, false })
        {
            await using var browser = await site.NewContextAsync();
            var page = await browser.NewPageAsync();
            await page.GotoAsync(site.Home);
            await page.GetByLabel("用户名").FillAsync("admin");
            await page.Locator("#password").FillAsync(first ? site.Settings["AdminPassword"]! : password);
            await page.Locator("#password").PressAsync("Enter");
            if (first)
            {
                await page.GetByLabel("新密码").FillAsync(password);
                await page.GetByLabel("新密码").PressAsync("Enter");
            }
            await page.WaitForURLAsync(site.Home + "#/workspace");
            Assert.Equal(200, (await browser.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        }
    }

    private sealed class RollbackProbe
    {
        private readonly IDbContextProvider<IamDbContext> contexts;
        private readonly IdentitySecurityLogManager audit;
        private readonly IUnitOfWorkManager units;

        public RollbackProbe(IDbContextProvider<IamDbContext> contexts,
            IdentitySecurityLogManager audit, IUnitOfWorkManager units)
        {
            this.contexts = contexts;
            this.audit = audit;
            this.units = units;
        }

        public async Task<IResult> RunAsync(CancellationToken ct)
        {
            if (units.Current is not { Options.IsTransactional: true } transaction) return Results.BadRequest();
            var db = await contexts.GetDbContextAsync();
            db.Applications.Add(new BusinessApplication("Probe", "Probe", "https://probe.example.org/", true));
            await transaction.SaveChangesAsync(ct);
            if (!await db.Applications.AnyAsync(x => x.Code == "Probe", ct)) return Results.BadRequest();

            // Identity security events commit independently of the ordinary request write.
            await audit.SaveAsync(new IdentitySecurityLogContext { Identity = "Nexus", Action = "RollbackProbe" });
            throw new InvalidOperationException("private-exception");
        }
    }
}
