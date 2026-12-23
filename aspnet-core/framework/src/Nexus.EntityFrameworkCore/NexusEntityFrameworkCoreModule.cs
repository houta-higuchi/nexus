using Microsoft.Extensions.DependencyInjection;
using Nexus.EntityFrameworkCore.Migration;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Nexus.EntityFrameworkCore;

[DependsOn(typeof(AbpEntityFrameworkCoreModule))]
public class NexusEntityFrameworkCoreModule : AbpModule
{
    public NexusEntityFrameworkCoreModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddTransient(typeof(MigrationRunner<,>));
    }
}
