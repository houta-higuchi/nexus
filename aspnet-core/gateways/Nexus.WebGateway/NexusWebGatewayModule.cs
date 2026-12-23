using Volo.Abp.Modularity;
using Nexus.Bff;
using Volo.Abp.Autofac;

[DependsOn(typeof(NexusBffModule),
    typeof(AbpAutofacModule))]
public class NexusWebGatewayModule : AbpModule
{
    public NexusWebGatewayModule()
    {
    }
}
