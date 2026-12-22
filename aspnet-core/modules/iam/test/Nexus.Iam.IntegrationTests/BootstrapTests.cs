using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using OpenIddict.Abstractions;
using Volo.Abp.Identity;
using Volo.Abp.Uow;
using Microsoft.Extensions.Configuration;
using StackExchange.Redis;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;
using Xunit;

public class BootstrapTests
{
    [Fact]
    public async Task Empty_environment_supports_repeatable_initialization()
    {
        await using var database = new PostgreSqlBuilder().WithImage("postgres:16-alpine").Build();
        await using var redis = new RedisBuilder().WithImage("redis:7-alpine").Build();
        await Task.WhenAll(database.StartAsync(), redis.StartAsync());
        using var cache = await ConnectionMultiplexer.ConnectAsync(redis.GetConnectionString());
        await cache.GetDatabase().PingAsync();
        var settings = new ConfigurationBuilder().AddInMemoryCollection().Build();
        settings["ConnectionStrings:Default"] = database.GetConnectionString();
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
            var services = scope.ServiceProvider;
            using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false);
            var provider = services.GetRequiredService<Volo.Abp.EntityFrameworkCore.IDbContextProvider<Nexus.Iam.IamDbContext>>();
            var db = await provider.GetDbContextAsync();
            Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
            Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync());
            await unit.CompleteAsync();
            await host.StopAsync();
        }
        await Bootstrap.RunAsync(settings);
        var password = "Ab1!" + Guid.NewGuid();
        var secret = Guid.NewGuid().ToString("N");
        await InspectAsync(settings, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            var admin = await users.FindByNameAsync("admin");
            Assert.NotNull(admin);
            Assert.True(admin.ShouldChangePasswordOnNextLogin);
            Assert.True((await users.ChangePasswordAsync(admin, settings["AdminPassword"]!, password)).Succeeded);
            var clients = services.GetRequiredService<IOpenIddictApplicationManager>();
            await clients.UpdateAsync((await clients.FindByClientIdAsync("iam-web"))!, secret);
        });
        await Bootstrap.RunAsync(settings);
        await InspectAsync(settings, async services =>
        {
            var users = services.GetRequiredService<IdentityUserManager>();
            var admin = await users.FindByNameAsync("admin");
            Assert.NotNull(admin);
            Assert.True(await users.CheckPasswordAsync(admin, password));
            Assert.True(await users.IsInRoleAsync(admin, "系统管理员"));
            Assert.Single(await users.GetUsersInRoleAsync("系统管理员"));
            var definitions = services.GetRequiredService<Volo.Abp.Authorization.Permissions.IPermissionDefinitionManager>();
            var grants = services.GetRequiredService<Volo.Abp.PermissionManagement.IPermissionGrantRepository>();
            var granted = await grants.GetListAsync("R", "系统管理员");
            Assert.Equal(9, granted.Count);
            foreach (var grant in granted) Assert.NotNull(await definitions.GetOrNullAsync(grant.Name));
            Assert.Contains(granted, g => g.Name == "File.Access");
            Assert.Contains(granted, g => g.Name == "IAM.Access");
            var clients = services.GetRequiredService<IOpenIddictApplicationManager>();
            var provider = services.GetRequiredService<Volo.Abp.EntityFrameworkCore.IDbContextProvider<Nexus.Iam.IamDbContext>>();
            var db = await provider.GetDbContextAsync();
            var applications = await db.Applications.ToListAsync();
            Assert.Equal(2, applications.Count);
            Assert.Contains(new Nexus.Iam.BusinessApplication("IAM", "IAM", "https://iam.example.org/", true), applications);
            Assert.Contains(new Nexus.Iam.BusinessApplication("File", "File", "https://file.example.org/", true), applications);
            Assert.Equal(2, await clients.CountAsync());
            Assert.NotNull(await clients.FindByClientIdAsync("file-web"));
            Assert.True(await clients.ValidateClientSecretAsync((await clients.FindByClientIdAsync("iam-web"))!, secret));
        });
    }

    internal static async Task InspectAsync(IConfiguration settings, Func<IServiceProvider, Task> action)
    {
        using var application = await Bootstrap.CreateAsync(settings);
        await application.InitializeAsync();
        using var scope = application.ServiceProvider.CreateScope();
        using var unit = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: true);
        await action(scope.ServiceProvider);
        await unit.CompleteAsync();
        await application.ShutdownAsync();
    }
}
