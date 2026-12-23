using Nexus.EntityFrameworkCore.PostgreSql;
using Nexus.EntityFrameworkCore.Registration;
using Nexus.TestBase;
using Volo.Abp.Modularity;
using Volo.Abp.Timing;

namespace Nexus.Sample.IntegrationTests.Data;

[DependsOn(typeof(NexusTestBaseModule), typeof(NexusEntityFrameworkCorePostgreSqlModule))]
public class CatalogDataModule : AbpModule
{
    public CatalogDataModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpClockOptions>(options => options.Kind = DateTimeKind.Utc);
        context.Services.AddNexusDbContext<CatalogDbContext>();
    }
}
