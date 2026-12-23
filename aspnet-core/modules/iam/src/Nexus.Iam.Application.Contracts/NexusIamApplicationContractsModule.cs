using Volo.Abp.Application;
using Volo.Abp.Authorization;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamDomainSharedModule),
    typeof(AbpDddApplicationContractsModule),
    typeof(AbpAuthorizationModule))]
public class NexusIamApplicationContractsModule : AbpModule
{
    public NexusIamApplicationContractsModule()
    {
    }
}
