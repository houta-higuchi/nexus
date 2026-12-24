using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.HttpApi.Host;
using Nexus.File.Worker;
using Nexus.Integration.TestBase.Fixtures;
using Volo.Abp.Modularity;
using Xunit;

namespace Nexus.File.IntegrationTests.Bootstrap;

public sealed class HostTests
{
    public HostTests()
    {
    }

    [Fact]
    public async Task Api_and_worker_start_independently_without_migrating_the_File_database()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        var settings = environment.Settings;
        var target = settings["ConnectionStrings:Default"]!;
        settings["ConnectionStrings:File"] = target;
        settings["ConnectionStrings:Default"] = "Host=127.0.0.1;Port=1;Database=unavailable";
        settings["Nacos:Enabled"] = "false";

        await using (var api = await FileHost.CreateAsync([], settings, builder => builder.UseTestServer()))
        {
            await api.StartAsync();
            using var client = api.GetTestClient();
            Assert.Equal("Healthy", await client.GetStringAsync("/health"));
            await CheckHostAsync(api, target, true);
            await api.StopAsync();
        }

        using var worker = await FileWorker.CreateAsync([], settings);
        await worker.StartAsync();
        await CheckHostAsync(worker, target, false);
        await worker.StopAsync();
    }

    private static async Task CheckHostAsync(IHost host, string target, bool http)
    {
        await using var scope = host.Services.CreateAsyncScope();
        var modules = scope.ServiceProvider.GetRequiredService<IModuleContainer>().Modules.Select(m => m.Type);
        Assert.Contains(typeof(NexusFileApplicationModule), modules);
        Assert.Contains(typeof(Storage.NexusFileStorageModule), modules);
        Assert.Equal(http, modules.Contains(typeof(HttpApi.NexusFileHttpApiModule)));

        var db = scope.ServiceProvider.GetRequiredService<FileDbContext>();
        Assert.Equal(target, db.Database.GetConnectionString());
        Assert.NotEmpty(await db.Database.GetPendingMigrationsAsync());
        Assert.Empty(await db.Database.GetAppliedMigrationsAsync());
    }
}
