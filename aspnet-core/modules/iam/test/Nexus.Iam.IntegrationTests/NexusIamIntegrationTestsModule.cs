using Nexus.Iam.EntityFrameworkCore;
using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.IntegrationTests;

[DependsOn(typeof(NexusTestBaseModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamIntegrationTestsModule : AbpModule
{
    public NexusIamIntegrationTestsModule()
    {
    }
}
