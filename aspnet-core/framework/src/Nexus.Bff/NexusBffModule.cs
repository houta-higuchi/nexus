using Nexus.Redis;
using Volo.Abp.AspNetCore;
using Volo.Abp.Modularity;

namespace Nexus.Bff;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(NexusRedisModule))]
public class NexusBffModule : AbpModule
{
    public NexusBffModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddHttpForwarder();
    }
}
