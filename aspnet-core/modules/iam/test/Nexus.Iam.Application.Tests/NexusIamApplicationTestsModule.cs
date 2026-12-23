using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamApplicationModule))]
public class NexusIamApplicationTestsModule : AbpModule
{
    public NexusIamApplicationTestsModule()
    {
    }
}
