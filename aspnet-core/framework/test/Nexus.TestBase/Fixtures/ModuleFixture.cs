using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.Modularity;

namespace Nexus.TestBase.Fixtures;

public static class ModuleFixture
{
    public static async Task RunAsync<TModule>(
        Func<IServiceProvider, Task> inspect, IConfiguration? settings = null, TimeProvider? clock = null)
        where TModule : AbpModule
    {
        using var configuration = new ConfigurationManager();
        if (settings != null) configuration.AddInMemoryCollection(settings.AsEnumerable());
        using var application = await AbpApplicationFactory.CreateAsync<TModule>(options =>
        {
            options.UseAutofac();
            options.Services.ReplaceConfiguration(configuration);
            if (clock != null) options.Services.AddSingleton(clock);
        });
        await application.InitializeAsync();
        try
        {
            await using var scope = application.ServiceProvider.CreateAsyncScope();
            await inspect(scope.ServiceProvider);
        }
        finally
        {
            await application.ShutdownAsync();
        }
    }
}
