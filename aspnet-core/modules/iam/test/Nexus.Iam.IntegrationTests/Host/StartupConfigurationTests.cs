using Microsoft.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Support;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Host;

public class StartupConfigurationTests
{
    private const string DevDefaultSigningKey =
        "nexus-iam-dev-only-signing-key-please-change-in-production";
    private const string ShortSigningKey = "short-signing-key-secret-value";

    [Fact]
    public async Task Startup_InvalidConfiguration_FailsFast_AndEnvironmentOverridesApply()
    {
        var invalidScenarios = new (string Name, string Environment, Dictionary<string, string?> Settings, string? Secret)[]
        {
            (
                "short signing key",
                "Development",
                new Dictionary<string, string?>
                {
                    ["Iam:Jwt:SigningKey"] = ShortSigningKey
                },
                ShortSigningKey
            ),
            (
                "blank signing key",
                "Development",
                new Dictionary<string, string?>
                {
                    ["Iam:Jwt:SigningKey"] = "   "
                },
                null
            ),
            (
                "development default signing key in production",
                "Production",
                new Dictionary<string, string?>
                {
                    ["Iam:Jwt:SigningKey"] = DevDefaultSigningKey,
                    ["Iam:Seed:InitialUser:Password"] = "ValidPass123"
                },
                DevDefaultSigningKey
            ),
            (
                "negative clock skew",
                "Development",
                new Dictionary<string, string?>
                {
                    ["Iam:Jwt:ClockSkewSeconds"] = "-1"
                },
                null
            ),
            (
                "invalid redirect whitelist uri",
                "Development",
                new Dictionary<string, string?>
                {
                    ["Iam:OAuth:RedirectWhitelist:iam-admin:0"] = "not-a-valid-uri"
                },
                null
            )
        };

        foreach (var scenario in invalidScenarios)
        {
            var exception = await Record.ExceptionAsync(async () =>
            {
                using var host = IamTestHost.Start(
                    settings: scenario.Settings,
                    environmentName: scenario.Environment);
                using var client = host.CreateClient();
                using var response = await client.GetAsync("/");
            });

            Assert.True(
                exception is not null,
                $"invalid configuration should fail fast: {scenario.Name}");

            if (scenario.Secret is not null)
            {
                Assert.DoesNotContain(
                    scenario.Secret,
                    exception!.ToString(),
                    StringComparison.Ordinal);
            }
        }

        using var validHost = IamTestHost.Start(
            settings: new Dictionary<string, string?>
            {
                ["Iam:Auth:AccessTokenLifetimeMinutes"] = "30"
            },
            environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(validHost);
        using var httpClient = validHost.CreateClient();
        using var httpResponse = await httpClient.GetAsync("/");
        Assert.True(
            (int)httpResponse.StatusCode < 500,
            $"unexpected server error status: {(int)httpResponse.StatusCode}");
        Assert.True(
            File.Exists(validHost.DatabasePath),
            $"database file missing: {validHost.DatabasePath}");
    }

    [Fact]
    public async Task Host_FirstStartMigratesAndRestartRetainsData()
    {
        var databasePath = IamTestHost.CreateTemporaryDatabasePath(out var rootDirectory);
        try
        {
            var userId = Guid.NewGuid();
            var appId = Guid.NewGuid();
            var user = TestDataFactory.CreateUser(
                id: userId,
                username: "restart-user",
                displayName: "重启保留用户",
                tokenVersion: 1);
            var app = TestDataFactory.CreateApp(
                id: appId,
                name: "重启保留应用",
                code: "restart-app",
                url: "http://localhost:5999/",
                description: "restart test");

            await using (var firstHost = IamTestHost.Start(
                databasePath: databasePath,
                environmentName: "Development"))
            {
                await IamTestHost.WaitForDatabaseAsync(firstHost);
                await firstHost.ExecuteAsync(async db =>
                {
                    db.Users.Add(user);
                    db.Apps.Add(app);
                    await db.SaveChangesAsync();
                });

                var storedUser = await firstHost.QueryAsync(
                    db => db.Users.SingleAsync(item => item.Id == userId));
                var storedApp = await firstHost.QueryAsync(
                    db => db.Apps.SingleAsync(item => item.Id == appId));

                Assert.Equal("restart-user", storedUser.Username);
                Assert.Equal("重启保留用户", storedUser.DisplayName);
                Assert.Equal(1, storedUser.TokenVersion);
                Assert.Equal("restart-app", storedApp.Code);
                Assert.Equal("重启保留应用", storedApp.Name);
            }

            Assert.True(
                File.Exists(databasePath),
                $"database file missing after first start: {databasePath}");

            await using (var restartedHost = IamTestHost.Start(
                databasePath: databasePath,
                environmentName: "Development"))
            {
                await IamTestHost.WaitForDatabaseAsync(restartedHost);

                var persistedUser = await restartedHost.QueryAsync(
                    db => db.Users.SingleAsync(item => item.Id == userId));
                var persistedApp = await restartedHost.QueryAsync(
                    db => db.Apps.SingleAsync(item => item.Id == appId));

                Assert.Equal("restart-user", persistedUser.Username);
                Assert.Equal("重启保留用户", persistedUser.DisplayName);
                Assert.Equal(1, persistedUser.TokenVersion);
                Assert.Equal("restart-app", persistedApp.Code);
                Assert.Equal("重启保留应用", persistedApp.Name);
                Assert.Equal("http://localhost:5999/", persistedApp.Url);
                Assert.Equal("restart test", persistedApp.Description);
            }
        }
        finally
        {
            IamTestHost.TryDeleteDirectory(rootDirectory);
        }
    }
}
