using Nexus.Iam.EntityFrameworkCore;
using Nexus.Iam.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Iam.IntegrationTests;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamIntegrationTestsModule : AbpModule
{
    public NexusIamIntegrationTestsModule()
    {
    }
}
