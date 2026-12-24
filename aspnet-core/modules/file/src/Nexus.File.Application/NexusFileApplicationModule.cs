using Microsoft.Extensions.DependencyInjection;
using Nexus.Application;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(NexusFileDomainModule),
    typeof(NexusFileApplicationContractsModule),
    typeof(NexusApplicationModule))]
public class NexusFileApplicationModule : AbpModule
{
    public NexusFileApplicationModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddMapperlyObjectMapper<NexusFileApplicationModule>();
    }
}
