using Nexus.AspNetCore;
using Nexus.Configuration.Nacos;
using Nexus.File.EntityFrameworkCore;
using Nexus.File.Storage;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.File.HttpApi.Host;

[DependsOn(typeof(NexusAspNetCoreModule),
    typeof(NexusFileHttpApiModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusFileApplicationModule),
    typeof(NexusFileEntityFrameworkCoreModule),
    typeof(NexusFileStorageModule),
    typeof(AbpAutofacModule))]
public class NexusFileHttpApiHostModule : AbpModule
{
    public NexusFileHttpApiHostModule()
    {
    }
}
