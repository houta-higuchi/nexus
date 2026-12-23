using Nexus.Configuration.Nacos;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi.Host;

[DependsOn(typeof(NexusConfigurationNacosModule),
    typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule),
    typeof(NexusIamHttpApiModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreModule))]
public class NexusIamHttpApiHostModule : AbpModule
{
    public NexusIamHttpApiHostModule()
    {
    }
}
