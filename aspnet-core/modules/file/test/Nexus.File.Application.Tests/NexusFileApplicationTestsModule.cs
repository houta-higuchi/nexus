using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.File.Application.Tests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusFileApplicationModule))]
public class NexusFileApplicationTestsModule : AbpModule
{
    public NexusFileApplicationTestsModule()
    {
    }
}
