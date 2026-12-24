using Nexus.EntityFrameworkCore.PostgreSql;
using Nexus.EntityFrameworkCore.Registration;
using Volo.Abp.Modularity;

namespace Nexus.File.EntityFrameworkCore;

[DependsOn(typeof(NexusFileDomainModule),
    typeof(NexusEntityFrameworkCorePostgreSqlModule))]
public class NexusFileEntityFrameworkCoreModule : AbpModule
{
    public NexusFileEntityFrameworkCoreModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddNexusDbContext<FileDbContext>(options => options.AddDefaultRepositories(includeAllEntities: true));
    }
}
