using Microsoft.Extensions.DependencyInjection;
using Nexus.Application;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamDomainModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(NexusApplicationModule))]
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
