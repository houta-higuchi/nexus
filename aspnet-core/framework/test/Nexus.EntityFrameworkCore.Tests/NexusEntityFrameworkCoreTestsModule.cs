using Microsoft.Extensions.DependencyInjection;
using Nexus.EntityFrameworkCore.PostgreSql;
using Nexus.EntityFrameworkCore.Registration;
using Nexus.EntityFrameworkCore.Tests.Products;
using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.EntityFrameworkCore.Tests;

[DependsOn(typeof(NexusTestBaseModule), typeof(NexusEntityFrameworkCorePostgreSqlModule))]
public class NexusEntityFrameworkCoreTestsModule : AbpModule
{
    public NexusEntityFrameworkCoreTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddNexusDbContext<ProductDbContext>();
    }
}
