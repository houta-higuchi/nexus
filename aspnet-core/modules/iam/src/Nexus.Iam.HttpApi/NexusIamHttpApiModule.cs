using Nexus.HttpApi;
using Nexus.HttpApi.Registration;
using Volo.Abp.Modularity;

namespace Nexus.Iam.HttpApi;

[DependsOn(typeof(NexusIamApplicationContractsModule),
    typeof(NexusHttpApiModule))]
public class NexusIamHttpApiModule : AbpModule
{
    public NexusIamHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<AdminFilter>();
        context.Services.AddNexusControllers<NexusIamHttpApiModule>();
    }
}
