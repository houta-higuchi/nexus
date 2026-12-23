using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.Iam.TestBase;

[DependsOn(typeof(AbpAutofacModule))]
public class NexusIamTestBaseModule : AbpModule
{
    public NexusIamTestBaseModule()
    {
    }
}
