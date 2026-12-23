using Nexus.Bff;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.WebGateway;

[DependsOn(typeof(NexusBffModule),
    typeof(AbpAutofacModule))]
public class NexusWebGatewayModule : AbpModule
{
    public NexusWebGatewayModule()
    {
    }
}
