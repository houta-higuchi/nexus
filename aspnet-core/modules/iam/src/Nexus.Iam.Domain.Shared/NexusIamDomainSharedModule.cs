using Volo.Abp.Modularity;
using Volo.Abp.Domain;

namespace Nexus.Iam;

[DependsOn(typeof(AbpDddDomainSharedModule))]
public class NexusIamDomainSharedModule : AbpModule
{
    public NexusIamDomainSharedModule()
    {
    }
}
