using Nexus.HttpApi.Errors;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Modularity;

namespace Nexus.HttpApi;

[DependsOn(typeof(AbpAspNetCoreMvcModule))]
public class NexusHttpApiModule : AbpModule
{
    public NexusHttpApiModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddTransient<IHttpExceptionStatusCodeFinder, NexusHttpStatusCodeFinder>();
        context.Services.AddTransient<IAbpAuthorizationExceptionHandler, NexusAuthorizationExceptionHandler>();
    }
}
