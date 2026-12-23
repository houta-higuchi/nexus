using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamTestBaseModule),
    typeof(NexusIamDomainModule))]
public class NexusIamDomainTestsModule : AbpModule
{
    public NexusIamDomainTestsModule()
    {
    }
}
