using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Application;
using Volo.Abp.Mapperly;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamDomainModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(AbpDddApplicationModule),
    typeof(AbpMapperlyModule))]
public class NexusIamApplicationModule : AbpModule
{
    public NexusIamApplicationModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<NexusIamApplicationModule>();
    }
}
