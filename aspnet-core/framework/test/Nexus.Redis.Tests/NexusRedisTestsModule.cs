using Nexus.AspNetCore;
using Volo.Abp.Modularity;

namespace Nexus.Redis.Tests;

[DependsOn(typeof(NexusAspNetCoreModule), typeof(NexusRedisModule))]
public class NexusRedisTestsModule : AbpModule
{
    public NexusRedisTestsModule()
    {
    }
}
