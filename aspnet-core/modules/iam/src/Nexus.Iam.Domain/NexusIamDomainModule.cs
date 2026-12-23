using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.Iam.Authentication;
using Nexus.Iam.Timing.Clocks;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.OpenIddict;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Timing;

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
        Configure<AbpClockOptions>(o => o.Kind = DateTimeKind.Utc);
        context.Services.Replace(ServiceDescriptor.Transient<IClock, TimeProviderClock>());
        // sid is also exposed in OIDC. Keep its random UUID separate from ordered entity keys.
        context.Services.TryAddSingleton(SimpleGuidGenerator.Instance);
        context.Services.AddTransient<IPasswordValidator<Volo.Abp.Identity.IdentityUser>, PasswordPolicy>();
        context.Services.PostConfigure<IdentityOptions>(options =>
        {
            options.Password.RequiredLength = PasswordLimits.MinLength;
            options.Password.RequireDigit = options.Password.RequireLowercase = false;
            options.Password.RequireNonAlphanumeric = options.Password.RequireUppercase = false;
        });
        // AuthServer and the administration API run in separate processes.
        Configure<OpenIddict.Core.OpenIddictCoreOptions>(o => o.DisableEntityCaching = true);
    }
}
