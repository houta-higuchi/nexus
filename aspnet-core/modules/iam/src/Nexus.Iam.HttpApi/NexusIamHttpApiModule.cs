using Volo.Abp.Modularity;
using Volo.Abp.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi;

[DependsOn(typeof(NexusIamApplicationContractsModule),
    typeof(AbpAspNetCoreMvcModule))]
public class NexusIamHttpApiModule : AbpModule
{
    public NexusIamHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddScoped<AdminFilter>();
        context.Services.AddControllers().AddApplicationPart(typeof(NexusIamHttpApiModule).Assembly);
    }
}
