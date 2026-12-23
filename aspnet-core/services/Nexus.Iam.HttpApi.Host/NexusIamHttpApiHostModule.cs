using Volo.Abp.Modularity;
using Volo.Abp.Autofac;
using Volo.Abp.AspNetCore;

namespace Nexus.Iam.HttpApi.Host;

[DependsOn(typeof(NexusIamApplicationModule),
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
