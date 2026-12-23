using Volo.Abp.Modularity;
using Volo.Abp.Autofac;
using Nexus.Iam;

[DependsOn(typeof(NexusIamEntityFrameworkCoreModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(AbpAutofacModule))]
public class NexusDbMigratorModule : AbpModule
{
    public NexusDbMigratorModule()
    {
    }
}
