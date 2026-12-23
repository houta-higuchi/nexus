using Volo.Abp.AspNetCore;
using Volo.Abp.Modularity;

namespace Nexus.Redis.Tests;

[DependsOn(typeof(AbpAspNetCoreModule), typeof(NexusRedisModule))]
public class NexusRedisTestsModule : AbpModule
{
    public NexusRedisTestsModule()
    {
    }
}
