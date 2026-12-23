using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(AbpDddDomainSharedModule))]
public class NexusIamDomainSharedModule : AbpModule
{
    public NexusIamDomainSharedModule()
    {
    }
}
