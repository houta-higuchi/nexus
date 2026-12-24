using Nexus.HttpApi;
using Nexus.HttpApi.Registration;
using Volo.Abp.Modularity;

namespace Nexus.File.HttpApi;

[DependsOn(typeof(NexusFileApplicationContractsModule),
    typeof(NexusHttpApiModule))]
public class NexusFileHttpApiModule : AbpModule
{
    public NexusFileHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddNexusControllers<NexusFileHttpApiModule>();
    }
}
