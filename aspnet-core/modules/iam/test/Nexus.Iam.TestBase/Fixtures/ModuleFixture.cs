using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.Modularity;

namespace Nexus.Iam.TestBase.Fixtures;

public static class ModuleFixture
{
    public static async Task RunAsync<TModule>(Func<IServiceProvider, Task> inspect, IConfiguration? settings = null)
        where TModule : AbpModule
    {
        using var application = await AbpApplicationFactory.CreateAsync<TModule>(options =>
        {
            options.UseAutofac();
            if (settings != null) options.Services.ReplaceConfiguration(settings);
        });
        await application.InitializeAsync();
        try
        {
            using var scope = application.ServiceProvider.CreateScope();
            await inspect(scope.ServiceProvider);
        }
        finally
        {
            await application.ShutdownAsync();
        }
    }
}
