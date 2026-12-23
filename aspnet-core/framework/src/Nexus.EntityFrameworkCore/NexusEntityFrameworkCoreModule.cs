using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Nexus.EntityFrameworkCore;

[DependsOn(typeof(AbpEntityFrameworkCoreModule))]
public class NexusEntityFrameworkCoreModule : AbpModule
{
    public NexusEntityFrameworkCoreModule()
    {
    }
}
