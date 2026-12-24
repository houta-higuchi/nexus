using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(AbpDddDomainSharedModule))]
public class NexusFileDomainSharedModule : AbpModule
{
    public NexusFileDomainSharedModule()
    {
    }
}
