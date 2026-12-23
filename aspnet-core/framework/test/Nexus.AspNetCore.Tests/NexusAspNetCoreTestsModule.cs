using Volo.Abp.Modularity;

namespace Nexus.AspNetCore.Tests;

[DependsOn(typeof(NexusAspNetCoreModule))]
public class NexusAspNetCoreTestsModule : AbpModule
{
    public NexusAspNetCoreTestsModule()
    {
    }
}
