using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp;
using Volo.Abp.Modularity;

namespace Nexus.TestBase.Tests;

[DependsOn(typeof(NexusTestBaseModule))]
public class NexusTestBaseTestsModule : AbpModule
{
    public NexusTestBaseTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.TryAddSingleton(TimeProvider.System);
        context.Services.AddSingleton<List<string>>();
        context.Services.AddScoped<Lease>();
    }

    public override Task OnApplicationShutdownAsync(ApplicationShutdownContext context)
    {
        context.ServiceProvider.GetRequiredService<List<string>>().Add("shutdown");
        return Task.CompletedTask;
    }

    internal sealed class Lease : IAsyncDisposable
    {
        private readonly List<string> _events;

        public Lease(List<string> events)
        {
            _events = events;
        }

        public ValueTask DisposeAsync()
        {
            _events.Add("released");
            return ValueTask.CompletedTask;
        }
    }
}
