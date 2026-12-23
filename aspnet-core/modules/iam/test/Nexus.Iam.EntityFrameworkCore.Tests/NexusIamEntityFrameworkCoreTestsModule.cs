using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamEntityFrameworkCoreModule))]
public class NexusIamEntityFrameworkCoreTestsModule : AbpModule
{
    public NexusIamEntityFrameworkCoreTestsModule()
    {
    }
}
