using Microsoft.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Support;
using Nexus.Iam.Security;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Seed;

public class SeedIdempotencyTests
{
    private const string DefaultUsername = "admin";
    private const string DefaultDisplayName = "平台管理员";
    private const string DefaultPassword = "Admin@123456";
    private const string ExpectedPasswordHashPrefix = "pbkdf2-sha256$100000$";

    [Fact]
    public async Task Seed_FirstStartCreatesInitialUserAndDefaultApps()
    {
        await using var host = IamTestHost.Start(environmentName: "Development");
        await IamTestHost.WaitForDatabaseAsync(host);

        var users = await host.QueryAsync(db => db.Users.AsNoTracking().ToListAsync());
        var user = Assert.Single(users.Where(item => item.Username == DefaultUsername));
        Assert.Equal(DefaultDisplayName, user.DisplayName);
        Assert.True(user.Enabled);
        Assert.Equal(0, user.TokenVersion);
        Assert.NotEqual(DefaultPassword, user.PasswordHash);
        Assert.DoesNotContain(DefaultPassword, user.PasswordHash, StringComparison.Ordinal);
        Assert.StartsWith(ExpectedPasswordHashPrefix, user.PasswordHash);
        Assert.True(new PasswordHasher().Verify(DefaultPassword, user.PasswordHash));
        Assert.Equal(1, users.Count);

        var apps = await host.QueryAsync(db => db.Apps.AsNoTracking().ToListAsync());
        Assert.Equal(2, apps.Count);

        var iamAdmin = Assert.Single(apps.Where(item => item.Code == "iam-admin"));
        Assert.Equal("IAM 管理后台", iamAdmin.Name);
        Assert.Equal("http://localhost:5666/", iamAdmin.Url);
        Assert.Equal("Nexus IAM 管理后台", iamAdmin.Description);

        var fileAdmin = Assert.Single(apps.Where(item => item.Code == "file-admin"));
        Assert.Equal("文件管理后台", fileAdmin.Name);
        Assert.Equal("http://localhost:5667/", fileAdmin.Url);
        Assert.Equal("Nexus 文件管理后台", fileAdmin.Description);
    }

    [Fact]
    public async Task Seed_RepeatedStartup_IsIdempotent_PreservesExistingAndSupportsConfigVariants()
    {
        var hasher = new PasswordHasher();
        const string changedPassword = "ChangedPass456";
        var changedPasswordHash = hasher.Hash(changedPassword);

        var databasePath = IamTestHost.CreateTemporaryDatabasePath(out var rootDirectory);
        try
        {
            Guid userId;
            Guid iamAdminId;
            Guid fileAdminId;

            await using (var firstHost = IamTestHost.Start(
                databasePath: databasePath,
                environmentName: "Development"))
            {
                await IamTestHost.WaitForDatabaseAsync(firstHost);

                var seededUsers = await firstHost.QueryAsync(
                    db => db.Users.AsNoTracking().ToListAsync());
                userId = Assert.Single(
                    seededUsers.Where(item => item.Username == DefaultUsername)).Id;

                var seededApps = await firstHost.QueryAsync(
                    db => db.Apps.AsNoTracking().ToListAsync());
                iamAdminId = Assert.Single(
                    seededApps.Where(item => item.Code == "iam-admin")).Id;
                fileAdminId = Assert.Single(
                    seededApps.Where(item => item.Code == "file-admin")).Id;

                await firstHost.ExecuteAsync(async db =>
                {
                    var user = await db.Users.SingleAsync(item => item.Id == userId);
                    user.DisplayName = "已修改显示名";
                    user.Enabled = false;
                    user.SetPassword(changedPasswordHash);

                    var app = await db.Apps.SingleAsync(item => item.Id == iamAdminId);
                    app.Update("已修改应用名称", "http://localhost:6001/", "已修改应用描述");

                    await db.SaveChangesAsync();
                });
            }

            await using (var restartedHost = IamTestHost.Start(
                databasePath: databasePath,
                environmentName: "Development"))
            {
                await IamTestHost.WaitForDatabaseAsync(restartedHost);

                var users = await restartedHost.QueryAsync(
                    db => db.Users.AsNoTracking().ToListAsync());
                Assert.Equal(1, users.Count);
                var user = Assert.Single(
                    users.Where(item => item.Username == DefaultUsername));
                Assert.Equal(userId, user.Id);
                Assert.Equal("已修改显示名", user.DisplayName);
                Assert.False(user.Enabled);
                Assert.Equal(changedPasswordHash, user.PasswordHash);
                Assert.True(hasher.Verify(changedPassword, user.PasswordHash));
                Assert.False(hasher.Verify(DefaultPassword, user.PasswordHash));

                var apps = await restartedHost.QueryAsync(
                    db => db.Apps.AsNoTracking().ToListAsync());
                Assert.Equal(2, apps.Count);
                var modifiedApp = Assert.Single(
                    apps.Where(item => item.Code == "iam-admin"));
                Assert.Equal(iamAdminId, modifiedApp.Id);
                Assert.Equal("已修改应用名称", modifiedApp.Name);
                Assert.Equal("http://localhost:6001/", modifiedApp.Url);
                Assert.Equal("已修改应用描述", modifiedApp.Description);

                var fileAdmin = Assert.Single(
                    apps.Where(item => item.Code == "file-admin"));
                Assert.Equal(fileAdminId, fileAdmin.Id);
                Assert.Equal("文件管理后台", fileAdmin.Name);
                Assert.Equal("http://localhost:5667/", fileAdmin.Url);
                Assert.Equal("Nexus 文件管理后台", fileAdmin.Description);
            }
        }
        finally
        {
            IamTestHost.TryDeleteDirectory(rootDirectory);
        }

        var customDatabasePath = IamTestHost.CreateTemporaryDatabasePath(out var customRootDirectory);
        try
        {
            await using (var customHost = IamTestHost.Start(
                settings: new Dictionary<string, string?>
                {
                    ["Iam:Seed:InitialUser:Username"] = "seed-operator",
                    ["Iam:Seed:InitialUser:DisplayName"] = "自定义种子管理员",
                    ["Iam:Seed:InitialUser:Password"] = "CustomSeed789",
                    ["Iam:Seed:DefaultApps:0:Name"] = "自定义管理后台",
                    ["Iam:Seed:DefaultApps:0:Code"] = "custom-admin",
                    ["Iam:Seed:DefaultApps:0:Url"] = "http://localhost:5777/",
                    ["Iam:Seed:DefaultApps:0:Description"] = "自定义管理后台描述"
                },
                databasePath: customDatabasePath,
                environmentName: "Development"))
            {
                await IamTestHost.WaitForDatabaseAsync(customHost);

                var users = await customHost.QueryAsync(
                    db => db.Users.AsNoTracking().ToListAsync());
                var user = Assert.Single(users);
                Assert.Equal("seed-operator", user.Username);
                Assert.Equal("自定义种子管理员", user.DisplayName);
                Assert.True(user.Enabled);
                Assert.NotEqual("CustomSeed789", user.PasswordHash);
                Assert.StartsWith(ExpectedPasswordHashPrefix, user.PasswordHash);
                Assert.True(hasher.Verify("CustomSeed789", user.PasswordHash));
                Assert.False(hasher.Verify(DefaultPassword, user.PasswordHash));

                var apps = await customHost.QueryAsync(
                    db => db.Apps.AsNoTracking().ToListAsync());
                Assert.Equal(2, apps.Count);
                var customApp = Assert.Single(
                    apps.Where(item => item.Code == "custom-admin"));
                Assert.Equal("自定义管理后台", customApp.Name);
                Assert.Equal("http://localhost:5777/", customApp.Url);
                Assert.Equal("自定义管理后台描述", customApp.Description);
                Assert.DoesNotContain(apps, item => item.Code == "iam-admin");
                var fileAdmin = Assert.Single(
                    apps.Where(item => item.Code == "file-admin"));
                Assert.Equal("http://localhost:5667/", fileAdmin.Url);
            }
        }
        finally
        {
            IamTestHost.TryDeleteDirectory(customRootDirectory);
        }

        var skipDatabasePath = IamTestHost.CreateTemporaryDatabasePath(out var skipRootDirectory);
        try
        {
            await using (var skipHost = IamTestHost.Start(
                settings: new Dictionary<string, string?>
                {
                    ["Iam:Jwt:SigningKey"] = "production-seed-test-signing-key-0123456789abcdef"
                },
                databasePath: skipDatabasePath,
                environmentName: "Production"))
            {
                await IamTestHost.WaitForDatabaseAsync(skipHost);

                var users = await skipHost.QueryAsync(
                    db => db.Users.AsNoTracking().ToListAsync());
                Assert.Empty(users);

                var apps = await skipHost.QueryAsync(
                    db => db.Apps.AsNoTracking().ToListAsync());
                Assert.Equal(2, apps.Count);
                Assert.Contains(
                    apps,
                    item => item.Code == "iam-admin" && item.Url == "http://localhost:5666/");
                Assert.Contains(
                    apps,
                    item => item.Code == "file-admin" && item.Url == "http://localhost:5667/");
            }
        }
        finally
        {
            IamTestHost.TryDeleteDirectory(skipRootDirectory);
        }
    }
}
