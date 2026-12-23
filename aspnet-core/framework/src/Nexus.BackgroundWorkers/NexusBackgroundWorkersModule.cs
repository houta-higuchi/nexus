using Volo.Abp.Autofac;
using Volo.Abp.Modularity;
using Volo.Abp.Uow;

namespace Nexus.BackgroundWorkers;

[DependsOn(typeof(AbpAutofacModule), typeof(AbpUnitOfWorkModule))]
public class NexusBackgroundWorkersModule : AbpModule
{
    public NexusBackgroundWorkersModule()
    {
    }
}
