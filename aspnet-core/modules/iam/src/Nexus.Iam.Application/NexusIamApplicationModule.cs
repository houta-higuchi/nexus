using Volo.Abp.Application;
using Volo.Abp.Modularity;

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
