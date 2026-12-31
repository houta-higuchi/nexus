using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.Applications;
using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.IntegrationTests.Fixtures;
using Nexus.Iam.Permissions;
using Nexus.Integration.TestBase.Fixtures;
using OpenIddict.Abstractions;
using StackExchange.Redis;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Xunit;
using DbBootstrap = Nexus.DbMigrator.Bootstrap;

namespace Nexus.Iam.IntegrationTests.Bootstrap;

public class BootstrapTests
{
    public BootstrapTests()
    {
    }

    [Fact]
    public async Task Schema_upgrade_does_not_run_initial_seed()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        var settings = environment.Settings;
        await DbBootstrap.RunAsync(settings, "iam-schema");
        await DbBootstrap.RunAsync(settings, "iam-schema");

        await Inspection.RunAsync<SeedFixture>(settings, async services =>
        {
            var db = await services.Contexts.GetDbContextAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.Empty(await db.Applications.ToListAsync());
            Assert.Null(await services.Users.FindByNameAsync("admin"));
        });
    }

    [Fact]
    public async Task Empty_environment_supports_repeatable_initialization()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await environment.StartRedisAsync();
        var settings = environment.Settings;
        using var cache = await ConnectionMultiplexer.ConnectAsync(settings["ConnectionStrings:Redis"]!);
        await cache.GetDatabase().PingAsync();
        settings["AdminPassword"] = "Z!" + Guid.NewGuid();
        foreach (var code in new[] { "IAM", "File" })
        {
            settings[code + ":Home"] = $"https://{code}.example.org/";
            settings[code + ":Secret"] = Guid.NewGuid().ToString("N");
        }
        await using (var host = await Nexus.Iam.HttpApi.Host.IamHost.CreateAsync(
            ["--urls=http://127.0.0.1:0"], settings))
        {
            await host.StartAsync();
            using var scope = host.Services.CreateScope();
            var state = ActivatorUtilities.CreateInstance<MigrationState>(scope.ServiceProvider);
            using var unit = state.Units.Begin(isTransactional: false);
            var db = await state.Contexts.GetDbContextAsync();
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync());
            await unit.CompleteAsync();
            await host.StopAsync();
        }
        var fileSecret = settings["File:Secret"];
        settings["File:Secret"] = null;
        await Assert.ThrowsAsync<InvalidOperationException>(() => DbBootstrap.RunAsync(settings));
        await Inspection.RunAsync<SeedFixture>(settings, async services =>
        {
            var db = await services.Contexts.GetDbContextAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.NotEmpty(await db.Database.GetAppliedMigrationsAsync());
            Assert.Null(await services.Users.FindByNameAsync("admin"));
            Assert.Empty(await db.Applications.ToListAsync());
            Assert.Equal(0, await services.Clients.CountAsync());
        });
        settings["File:Secret"] = fileSecret;
        await DbBootstrap.RunAsync(settings);
        var password = "Ab1!" + Guid.NewGuid();
        var secret = Guid.NewGuid().ToString("N");
        await Inspection.RunAsync<SeedFixture>(settings, async services =>
        {
            var users = services.Users;
            var admin = await users.FindByNameAsync("admin");
            Assert.NotNull(admin);
            Assert.True(admin.ShouldChangePasswordOnNextLogin);
            Assert.True((await users.ChangePasswordAsync(admin, settings["AdminPassword"]!, password)).Succeeded);
            var clients = services.Clients;
            await clients.UpdateAsync((await clients.FindByClientIdAsync("iam-web"))!, secret);
        });
        await DbBootstrap.RunAsync(settings);
        await Inspection.RunAsync<SeedFixture>(settings, async services =>
        {
            var users = services.Users;
            var admin = await users.FindByNameAsync("admin");
            Assert.NotNull(admin);
            Assert.True(await users.CheckPasswordAsync(admin, password));
            Assert.True(await users.IsInRoleAsync(admin, "系统管理员"));
            Assert.Single(await users.GetUsersInRoleAsync("系统管理员"));
            var group = Assert.Single(await services.Definitions.GetGroupsAsync(), g => g.Name == "Nexus");
            var granted = await services.Grants.GetListAsync("R", "系统管理员");
            var expected = IamPermissions.Names.Order(StringComparer.Ordinal);
            Assert.Equal(expected, group.Permissions.Select(p => p.Name).Order(StringComparer.Ordinal));
            Assert.Equal(["File.Access", "File.Workbench", "IAM.Access", "IAM.Applications", "IAM.Audit",
                "IAM.Clients", "IAM.Roles", "IAM.Sessions", "IAM.Users"],
                granted.Select(g => g.Name).Order(StringComparer.Ordinal));
            var clients = services.Clients;
            var provider = services.Contexts;
            var db = await provider.GetDbContextAsync();
            Assert.Empty(await db.Database.GetPendingMigrationsAsync());
            Assert.False(db.Database.HasPendingModelChanges());
            var applications = await db.Applications.ToListAsync();
            Assert.Equal(2, applications.Count);
            Assert.Contains(new BusinessApplication("IAM", "IAM", "https://iam.example.org/", true), applications);
            Assert.Contains(new BusinessApplication("File", "File", "https://file.example.org/", true), applications);
            Assert.Equal(2, await clients.CountAsync());
            Assert.NotNull(await clients.FindByClientIdAsync("file-web"));
            Assert.True(await clients.ValidateClientSecretAsync((await clients.FindByClientIdAsync("iam-web"))!, secret));
        });
    }

    private sealed class MigrationState
    {
        private readonly IUnitOfWorkManager _units;
        private readonly Volo.Abp.EntityFrameworkCore.IDbContextProvider<IamDbContext> _contexts;

        public MigrationState(
            IUnitOfWorkManager units,
            Volo.Abp.EntityFrameworkCore.IDbContextProvider<IamDbContext> contexts)
        {
            _units = units;
            _contexts = contexts;
        }

        public IUnitOfWorkManager Units
        {
            get { return _units; }
        }

        public Volo.Abp.EntityFrameworkCore.IDbContextProvider<IamDbContext> Contexts
        {
            get { return _contexts; }
        }
    }
}
