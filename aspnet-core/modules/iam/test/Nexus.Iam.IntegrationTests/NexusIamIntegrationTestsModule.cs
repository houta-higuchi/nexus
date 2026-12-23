using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamIntegrationTestsModule : AbpModule
{
    public NexusIamIntegrationTestsModule()
    {
    }
}
