using Nexus.Iam;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.DbMigrator;

[DependsOn(typeof(NexusIamEntityFrameworkCoreModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(AbpAutofacModule))]
public class NexusDbMigratorModule : AbpModule
{
    public NexusDbMigratorModule()
    {
    }
}
