using Volo.Abp.Modularity;
using Volo.Abp.Autofac;
using Volo.Abp.AspNetCore;
using Nexus.Iam;

[DependsOn(typeof(NexusIamApplicationModule),
    typeof(NexusIamEntityFrameworkCoreModule),
    typeof(AbpAutofacModule),
    typeof(AbpAspNetCoreModule))]
public class NexusAuthServerModule : AbpModule
{
    public NexusAuthServerModule()
    {
    }
}
