using Microsoft.Extensions.DependencyInjection;
using Nexus.Domain.Shared.Localization;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(AbpDddDomainSharedModule))]
public class NexusIamDomainSharedModule : AbpModule
{
    public NexusIamDomainSharedModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddSingleton(new ErrorMessages<NexusIamDomainSharedModule>("Localization.AdminMessages"));
    }
}
