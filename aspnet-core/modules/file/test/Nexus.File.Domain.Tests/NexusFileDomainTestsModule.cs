using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.File.Domain.Tests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusFileDomainModule))]
public class NexusFileDomainTestsModule : AbpModule
{
    public NexusFileDomainTestsModule()
    {
    }
}
