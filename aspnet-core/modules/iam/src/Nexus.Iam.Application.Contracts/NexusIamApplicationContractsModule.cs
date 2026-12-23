using Volo.Abp.Modularity;
using Volo.Abp.Application;
using Volo.Abp.Authorization;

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
