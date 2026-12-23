using Nexus.Iam.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.EntityFrameworkCore.Tests;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamEntityFrameworkCoreTestsModule : AbpModule
{
    public NexusIamEntityFrameworkCoreTestsModule()
    {
    }
}
