using Nexus.AspNetCore;
using Nexus.AspNetCore.Options;
using Nexus.BackgroundWorkers;
using Nexus.Configuration.Nacos;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi.Host;

[DependsOn(typeof(NexusAspNetCoreModule),
    typeof(NexusConfigurationNacosModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule),
    typeof(NexusIamHttpApiModule),
    typeof(NexusBackgroundWorkersModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreModule))]
public class NexusIamHttpApiHostModule : AbpModule
{
    public NexusIamHttpApiHostModule()
    {
    }

    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        PreConfigure<NexusWebOptions>(options => options.OrdinaryApi = false);
    }
}
