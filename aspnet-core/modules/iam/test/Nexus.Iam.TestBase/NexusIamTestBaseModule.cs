using Volo.Abp.Modularity;
using Volo.Abp.Autofac;

namespace Nexus.Iam;

[DependsOn(typeof(AbpAutofacModule))]
public class NexusIamTestBaseModule : AbpModule
{
    public NexusIamTestBaseModule()
    {
    }
}
