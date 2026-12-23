using Microsoft.Extensions.DependencyInjection;
using Nexus.EntityFrameworkCore.PostgreSql.Configuration;
using Nexus.EntityFrameworkCore.Registration;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.PostgreSql;
using Volo.Abp.Modularity;

namespace Nexus.EntityFrameworkCore.PostgreSql;

[DependsOn(typeof(NexusEntityFrameworkCoreModule), typeof(AbpEntityFrameworkCorePostgreSqlModule))]
public class NexusEntityFrameworkCorePostgreSqlModule : AbpModule
{
    public NexusEntityFrameworkCorePostgreSqlModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddSingleton<NexusDbContextProvider>(database => database.UseNpgsql(PostgreSqlOptions.Configure));
    }
}
