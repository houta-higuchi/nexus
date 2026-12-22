using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.EntityFrameworkCore.PostgreSql;
using Volo.Abp.Identity.EntityFrameworkCore;
using Volo.Abp.OpenIddict.EntityFrameworkCore;
using Volo.Abp.PermissionManagement.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Nexus.Iam;

[DependsOn(typeof(AbpEntityFrameworkCorePostgreSqlModule),
    typeof(AbpIdentityEntityFrameworkCoreModule), typeof(AbpOpenIddictEntityFrameworkCoreModule),
    typeof(AbpPermissionManagementEntityFrameworkCoreModule))]
public class IamModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.TryAddSingleton(TimeProvider.System);
        context.Services.AddTransient<IPasswordValidator<Volo.Abp.Identity.IdentityUser>, PasswordPolicy>();
        context.Services.PostConfigure<IdentityOptions>(options =>
        {
            options.Password.RequiredLength = 15;
            options.Password.RequireDigit = options.Password.RequireLowercase = false;
            options.Password.RequireNonAlphanumeric = options.Password.RequireUppercase = false;
        });
        context.Services.AddAbpDbContext<IamDbContext>();
        Configure<Volo.Abp.Timing.AbpClockOptions>(o => o.Kind = DateTimeKind.Utc);
        // AuthServer and the administration API run in separate processes.
        Configure<OpenIddict.Core.OpenIddictCoreOptions>(o => o.DisableEntityCaching = true);
        Configure<AbpDbContextOptions>(o =>
        {
            o.UseNpgsql();
            o.PreConfigure(ctx => ctx.DbContextOptions.AddInterceptors(new SecurityLogInterceptor()));
        });
    }
}

