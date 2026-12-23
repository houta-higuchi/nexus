using Nexus.Iam;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.AspNetCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.AuthServer;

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
