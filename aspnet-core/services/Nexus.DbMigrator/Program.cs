using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.Autofac;

await Bootstrap.RunAsync(new ConfigurationBuilder().AddEnvironmentVariables().Build(), args);

public static class Bootstrap
{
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
