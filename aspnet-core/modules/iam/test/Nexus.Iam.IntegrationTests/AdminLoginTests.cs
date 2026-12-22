using Volo.Abp.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Testcontainers.PostgreSql;
using Xunit;

public class AdminLoginTests
{
    [Fact]
    public async Task Admin_must_replace_bootstrap_password_before_enrollment()
    {
        await using var database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await database.StartAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Default"] = database.GetConnectionString();
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        settings["Issuer"] = "https://sso.example.org/";
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await Bootstrap.RunAsync(settings);
        await using var app = await AuthServer.CreateAsync(["--environment=Testing"], settings,
            web => web.UseTestServer());
        await app.StartAsync();
        using var client = app.GetTestClient();
        client.BaseAddress = new Uri(settings["Issuer"]!);
        var context = await client.GetAsync("/auth/context");
        client.DefaultRequestHeaders.Add("Cookie", context.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        var data = await context.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Add("X-CSRF-TOKEN", data.GetProperty("csrfToken").GetString());

        var password = settings["AdminPassword"]!;
        async Task<JsonElement> Challenge(string? newPassword = null, string? otp = null)
        {
            var result = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password, newPassword, otp });
            Assert.Equal(409, (int)result.StatusCode);
            Assert.False(result.Headers.Contains("Set-Cookie"));
            return await result.Content.ReadFromJsonAsync<JsonElement>();
        }
        foreach (var invalid in new[] { null, password, "123456789012345", "password123456789", "fourteenletter", new string('x', 129) })
        {
            var challenge = await Challenge(invalid, "123456");
            Assert.Equal("password", challenge.GetProperty("step").GetString());
            Assert.Equal(JsonValueKind.Null, challenge.GetProperty("key").ValueKind);
        }
        const string next = "quietforestpath";
        var enrollment = await Challenge(next);
        Assert.Equal("enroll", enrollment.GetProperty("step").GetString());
        Assert.NotEmpty(enrollment.GetProperty("key").GetString()!);

        await BootstrapTests.InspectAsync(settings, async services =>
        {
            var db = await services.GetRequiredService<Volo.Abp.EntityFrameworkCore.IDbContextProvider<Nexus.Iam.IamDbContext>>()
                .GetDbContextAsync();
            db.Remove(db.Set<Volo.Abp.PermissionManagement.PermissionGrant>().Single(x => x.Name == "IAM.Access"));
        });
        var otp = Totp(enrollment.GetProperty("key").GetString()!);
        var denied = await client.PostAsJsonAsync("/auth/login", new
        {
            userName = "admin", password = next, otp,
            returnUrl = "/connect/authorize?client_id=iam-web&redirect_uri=https://iam.example.org/bff/callback"
        });
        Assert.Equal(403, (int)denied.StatusCode);
        var portal = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password = next, otp });
        Assert.NotEmpty((await portal.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("recoveryCode").GetString()!);

        settings["RecoveryPassword"] = "Z!" + Guid.NewGuid();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Bootstrap.RunAsync(settings, ["recover-admin", "reader"]));
        await Bootstrap.RunAsync(settings, ["recover-admin", "admin"]);
        var oldLogin = await client.PostAsJsonAsync("/auth/login", new { userName = "admin", password = next });
        Assert.Equal(401, (int)oldLogin.StatusCode);
        password = settings["RecoveryPassword"]!;
        Assert.Equal("password", (await Challenge()).GetProperty("step").GetString());
        var replacement = await Challenge("river pine leaves");
        Assert.Equal("enroll", replacement.GetProperty("step").GetString());
        Assert.False(enrollment.GetProperty("key").GetString() == replacement.GetProperty("key").GetString());
        await BootstrapTests.InspectAsync(settings, async services =>
        {
            var logs = await services.GetRequiredService<IIdentitySecurityLogRepository>().GetListAsync(maxResultCount: 100);
            var action = Assert.Single(logs, x => x.Action == "OfflineAdminRecovery");
            Assert.Equal(Environment.UserName, action.UserName);
            Assert.True(action.ExtraProperties.ContainsKey("TargetId"));
            Assert.True(JsonSerializer.Serialize(logs).IndexOf(password, StringComparison.Ordinal) < 0);
        });
    }

    // Generate a real six-digit code as an independent authenticator would.
    internal static string Totp(string key)
    {
        var secret = new List<byte>();
        var buffer = 0;
        var bits = 0;
        foreach (var c in key)
        {
            buffer = (buffer << 5) | "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567".IndexOf(c);
            bits += 5;
            if (bits >= 8)
            {
                bits -= 8;
                secret.Add((byte)(buffer >> bits));
            }
        }
        Span<byte> counter = stackalloc byte[8];
        System.Buffers.Binary.BinaryPrimitives.WriteInt64BigEndian(counter, DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30);
        var mac = System.Security.Cryptography.HMACSHA1.HashData(secret.ToArray(), counter);
        var value = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(mac.AsSpan(mac[^1] & 15));
        return ((value & int.MaxValue) % 1000000).ToString("D6");
    }

    [BrowserFact]
    public async Task Administrator_enrolls_and_recovers_without_restoring_old_sessions()
    {
        await using var site = new BrowserFixture();
        await site.StartAsync();
        await using var first = await site.NewContextAsync();
        var page = await first.NewPageAsync();
        var password = site.Settings["AdminPassword"]!;
        async Task Submit() => await page.Locator("[type=submit]").ClickAsync();
        async Task Start()
        {
            await page.GotoAsync(site.Home);
            await page.GetByLabel("用户名").FillAsync("admin");
            await page.Locator("#password").FillAsync(password);
            await Submit();
        }
        async Task Verify(string value)
        {
            await page.Locator("#otp").FillAsync(value);
            await Submit();
        }
        async Task<string> Enroll()
        {
            var key = await page.Locator("#key").InnerTextAsync();
            await Verify(Totp(key));
            var code = await page.Locator("#recovery").InnerTextAsync();
            await page.GetByText("已保存，继续").ClickAsync();
            await page.WaitForURLAsync(site.Home + "#/workspace");
            return code;
        }
        await Start();
        password = string.Concat(Enumerable.Repeat("pale maple leaf ", 7)) + "azure green tree";
        Assert.Equal(128, password.Length);
        await page.GetByLabel("新密码").FillAsync(password);
        await Submit();
        var secret = await page.Locator("#key").InnerTextAsync();
        await Verify("invalid");
        await page.GetByRole(Microsoft.Playwright.AriaRole.Alert).WaitForAsync();
        Assert.Equal(401, (await first.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        var recovery = await Enroll();
        var recent = await first.APIRequest.GetAsync(site.Settings["Issuer"] + "auth/profile/logins");
        Assert.Contains((await recent.JsonAsync())!.Value.EnumerateArray(), row =>
            row.GetProperty("result").GetString() == "失败" && row.GetProperty("application").GetString() == "IAM");

        await using var second = await site.NewContextAsync();
        page = await second.NewPageAsync();
        await Start();
        await page.Locator("#otp").WaitForAsync();
        Assert.Equal(0, await page.Locator("#key").CountAsync());
        await Verify("invalid");
        await page.GetByRole(Microsoft.Playwright.AriaRole.Alert).WaitForAsync();
        await Verify(Totp(secret));
        await page.WaitForURLAsync(site.Home + "#/workspace");

        await using var third = await site.NewContextAsync();
        page = await third.NewPageAsync();
        await Start();
        await Verify(recovery);
        var replacement = await page.Locator("#key").InnerTextAsync();
        Assert.False(secret == replacement);
        Assert.Equal(401, (await first.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        Assert.Equal(401, (await second.APIRequest.GetAsync(site.Home + "bff/user")).Status);
        await Enroll();

        await using var fourth = await site.NewContextAsync();
        page = await fourth.NewPageAsync();
        await Start();
        await Verify(recovery);
        await page.GetByRole(Microsoft.Playwright.AriaRole.Alert).WaitForAsync();
        Assert.Equal(0, await page.Locator("#key").CountAsync());
        await BootstrapTests.InspectAsync(site.Settings, async services =>
        {
            var logs = await services.GetRequiredService<IIdentitySecurityLogRepository>().GetListAsync(maxResultCount: 100);
            Assert.Contains(logs, x => x.Action == "PasswordChanged");
            Assert.Contains(logs, x => x.Action == "TotpRecovered");
            var json = JsonSerializer.Serialize(logs);
            foreach (var value in new[] { secret, replacement, recovery, password, site.Settings["AdminPassword"]! })
                Assert.True(json.IndexOf(value, StringComparison.Ordinal) < 0);
        });
    }
}
