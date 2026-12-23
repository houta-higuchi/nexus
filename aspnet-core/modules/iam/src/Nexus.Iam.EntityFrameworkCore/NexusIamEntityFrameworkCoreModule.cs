using Microsoft.Extensions.DependencyInjection;
using Nexus.EntityFrameworkCore.PostgreSql;
using Nexus.EntityFrameworkCore.Registration;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.DependencyInjection;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;

namespace Nexus.Iam.EntityFrameworkCore;

[DependsOn(typeof(NexusIamDomainModule),
    typeof(NexusEntityFrameworkCorePostgreSqlModule),
    typeof(AbpIdentityEntityFrameworkCoreModule), typeof(AbpOpenIddictEntityFrameworkCoreModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule))]
public class NexusIamEntityFrameworkCoreModule : AbpModule
{
    public NexusIamEntityFrameworkCoreModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddNexusDbContext<IamDbContext>();
        context.Services.ConfigureNexusDbContext<IdentityDbContext>();
        context.Services.ConfigureNexusDbContext<OpenIddictDbContext>();
        context.Services.ConfigureNexusDbContext<PermissionManagementDbContext>();

        context.Services.AddOptions<AbpDbContextOptions>().Configure<TimeProvider>((options, time) =>
        {
            void AddInterceptors(AbpDbContextConfigurationContext database) =>
                database.DbContextOptions.AddInterceptors(
                    new SecurityLogInterceptor(time), new UniqueConstraintInterceptor());

            options.PreConfigure<IamDbContext>(AddInterceptors);
            options.PreConfigure<IdentityDbContext>(AddInterceptors);
            options.PreConfigure<OpenIddictDbContext>(AddInterceptors);
            options.PreConfigure<PermissionManagementDbContext>(AddInterceptors);
        });
    }
}
