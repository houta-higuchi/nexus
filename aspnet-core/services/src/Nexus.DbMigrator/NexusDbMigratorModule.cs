using Nexus.EntityFrameworkCore;
using Nexus.File.EntityFrameworkCore;
using Nexus.Iam;
using Nexus.Iam.EntityFrameworkCore;
using Volo.Abp.Autofac;
using Volo.Abp.Modularity;

namespace Nexus.DbMigrator;

[DependsOn(typeof(NexusEntityFrameworkCoreModule),
    typeof(NexusFileEntityFrameworkCoreModule),
    typeof(NexusIamEntityFrameworkCoreModule),
    typeof(NexusIamApplicationContractsModule),
    typeof(AbpAutofacModule))]
public class NexusDbMigratorModule : AbpModule
{
    public NexusDbMigratorModule()
    {
    }
}
