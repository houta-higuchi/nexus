using Nexus.Configuration.Nacos;
using Nexus.AspNetCore;
using Nexus.AspNetCore.Options;
using Nexus.Iam;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.AuthServer;

[DependsOn(typeof(NexusAspNetCoreModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreModule))]
public class NexusAuthServerModule : AbpModule
{
    public NexusAuthServerModule()
    {
    }

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<NexusWebOptions>(options => options.OrdinaryApi = false);
    }
}
