using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.DbMigrator.Commands;
using Volo.Abp;
using Volo.Abp.Autofac;

namespace Nexus.DbMigrator;

public static class Bootstrap
{
    private static Task Main(string[] args) =>
        RunAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build(), args);

    public static Task<IAbpApplicationWithInternalServiceProvider> CreateAsync(IConfiguration configuration) =>
        AbpApplicationFactory.CreateAsync<NexusDbMigratorModule>(options =>
        {
            options.UseAutofac();
            options.Services.ReplaceConfiguration(configuration);
            options.Services.AddScoped<MigrationCommand>();
        });
    public static async Task RunAsync(IConfiguration configuration, params string[] args)
    {
        using var application = await CreateAsync(configuration);
        await application.InitializeAsync();
        try
        {
            using var scope = application.ServiceProvider.CreateScope();
            await scope.ServiceProvider.GetRequiredService<MigrationCommand>().RunAsync(args);
        }
        finally
        {
            await application.ShutdownAsync();
        }
    }
}
