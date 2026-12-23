using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.Iam.Authentication;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam;

[DependsOn(typeof(NexusIamDomainSharedModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpOpenIddictDomainModule),
    typeof(AbpPermissionManagementDomainModule))]
public class NexusIamDomainModule : AbpModule
{
    public NexusIamDomainModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.TryAddSingleton(TimeProvider.System);
        context.Services.AddTransient<IPasswordValidator<Volo.Abp.Identity.IdentityUser>, PasswordPolicy>();
        context.Services.PostConfigure<IdentityOptions>(options =>
        {
            options.Password.RequiredLength = PasswordLimits.MinLength;
            options.Password.RequireDigit = options.Password.RequireLowercase = false;
            options.Password.RequireNonAlphanumeric = options.Password.RequireUppercase = false;
        });
        Configure<Volo.Abp.Timing.AbpClockOptions>(o => o.Kind = DateTimeKind.Utc);
        // AuthServer and the administration API run in separate processes.
        Configure<OpenIddict.Core.OpenIddictCoreOptions>(o => o.DisableEntityCaching = true);
    }
}
