using Volo.Abp.Application;
using Volo.Abp.Mapperly;
using Volo.Abp.Modularity;

namespace Nexus.Application;

[DependsOn(typeof(AbpDddApplicationModule), typeof(AbpMapperlyModule))]
public class NexusApplicationModule : AbpModule
{
    public NexusApplicationModule()
    {
    }
}
