using Volo.Abp.Application;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(NexusFileDomainSharedModule),
    typeof(AbpDddApplicationContractsModule))]
public class NexusFileApplicationContractsModule : AbpModule
{
    public NexusFileApplicationContractsModule()
    {
    }
}
