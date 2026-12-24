using Nexus.AspNetCore;
using Nexus.Bff;
using Volo.Abp.Modularity;

namespace Nexus.Redis.Tests;

[DependsOn(typeof(NexusAspNetCoreModule), typeof(NexusRedisModule), typeof(NexusBffModule))]
public class NexusRedisTestsModule : AbpModule
{
    public NexusRedisTestsModule()
    {
    }
}
