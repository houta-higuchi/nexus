using Volo.Abp.Modularity;
using Volo.Abp.Application;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamDomainModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(AbpDddApplicationModule))]
public class NexusIamApplicationModule : AbpModule
{
    public NexusIamApplicationModule()
    {
    }
}
