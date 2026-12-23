using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.PostgreSql;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

[DependsOn(typeof(NexusIamDomainModule),
    typeof(AbpEntityFrameworkCorePostgreSqlModule),
    typeof(AbpIdentityEntityFrameworkCoreModule), typeof(AbpOpenIddictEntityFrameworkCoreModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule))]
public class NexusIamEntityFrameworkCoreModule : AbpModule
{
    public NexusIamEntityFrameworkCoreModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<IamDbContext>();
        context.Services.AddOptions<AbpDbContextOptions>().Configure<TimeProvider>((o, time) =>
        {
            o.UseNpgsql();
            o.PreConfigure(ctx => ctx.DbContextOptions.AddInterceptors(
                new SecurityLogInterceptor(time), new UniqueConstraintInterceptor()));
        });
    }
}
