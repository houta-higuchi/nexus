using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.EntityFrameworkCore.Tests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamEntityFrameworkCoreTestsModule : AbpModule
{
    public NexusIamEntityFrameworkCoreTestsModule()
    {
    }
}
