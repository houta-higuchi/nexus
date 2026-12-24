using Volo.Abp.Modularity;

namespace Nexus.File.Storage;

[DependsOn(typeof(NexusFileDomainModule))]
public class NexusFileStorageModule : AbpModule
{
    public NexusFileStorageModule()
    {
    }
}
