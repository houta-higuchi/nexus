using Nexus.Configuration.Nacos;
using Nexus.AspNetCore;
using Nexus.AspNetCore.Options;
using Nexus.Bff;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.WebGateway;

[DependsOn(typeof(NexusAspNetCoreModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusBffModule),
    typeof(AbpAutofacModule))]
public class NexusWebGatewayModule : AbpModule
{
    public NexusWebGatewayModule()
    {
    }

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<NexusWebOptions>(options => options.OrdinaryApi = false);
    }
}
