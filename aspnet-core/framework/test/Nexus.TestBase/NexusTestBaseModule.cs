using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.TestBase;

[DependsOn(typeof(AbpAutofacModule))]
public class NexusTestBaseModule : AbpModule
{
    public NexusTestBaseModule()
    {
    }
}
