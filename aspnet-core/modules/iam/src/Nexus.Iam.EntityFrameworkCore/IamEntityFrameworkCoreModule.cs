using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.EntityFrameworkCore.Repositories;
using Nexus.Iam.Repositories;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Nexus.Iam.EntityFrameworkCore;

[DependsOn(typeof(IamDomainModule), typeof(AbpEntityFrameworkCoreModule))]
public class IamEntityFrameworkCoreModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAbpDbContext<IamDbContext>(options =>
        {
            options.AddDefaultRepositories(includeAllEntities: true);
        });

        context.Services.AddScoped<IIamUserRepository, EfCoreIamUserRepository>();
        context.Services.AddScoped<IIamAppRepository, EfCoreIamAppRepository>();
        context.Services.AddScoped<ISsoSessionRepository, EfCoreSsoSessionRepository>();
        context.Services.AddScoped<IAuthorizationCodeRepository, EfCoreAuthorizationCodeRepository>();
        context.Services.AddScoped<IRevokedTokenRepository, EfCoreRevokedTokenRepository>();
    }
}
