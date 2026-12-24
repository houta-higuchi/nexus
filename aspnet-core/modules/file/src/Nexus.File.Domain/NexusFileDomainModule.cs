using Volo.Abp.Domain;
using Volo.Abp.Timing;
using Volo.Abp.Modularity;

namespace Nexus.File;

[DependsOn(typeof(NexusFileDomainSharedModule),
    typeof(AbpDddDomainModule))]
public class NexusFileDomainModule : AbpModule
{
    public NexusFileDomainModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpClockOptions>(options => options.Kind = DateTimeKind.Utc);
    }
}
