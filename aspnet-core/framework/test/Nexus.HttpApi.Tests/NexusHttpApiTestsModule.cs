using System.Net;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Nexus.AspNetCore;
using Nexus.HttpApi.Registration;
using Nexus.HttpApi.Tests.Publication;
using Volo.Abp.AspNetCore.ExceptionHandling;
using Volo.Abp.Modularity;

namespace Nexus.HttpApi.Tests;

[DependsOn(typeof(NexusAspNetCoreModule), typeof(NexusHttpApiModule))]
public class NexusHttpApiTestsModule : AbpModule
{
    public NexusHttpApiTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, ReaderAuthentication>("Test", _ => { });
        Configure<AbpExceptionHttpStatusCodeOptions>(options =>
            options.Map("Nexus.Catalog:Duplicate", HttpStatusCode.Conflict));
        context.Services.AddNexusCrudControllers<NexusHttpApiTestsModule>();
    }
}
