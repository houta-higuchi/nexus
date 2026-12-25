using Nexus.Domain.Shared.Localization;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Domain;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(AbpDddDomainSharedModule))]
public class NexusFileDomainSharedModule : AbpModule
{
    public NexusFileDomainSharedModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddSingleton(new ErrorMessages<NexusFileDomainSharedModule>("Localization.FileMessages"));
    }
}
