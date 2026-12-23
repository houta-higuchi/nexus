using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Application;
using Nexus.AspNetCore;
using Nexus.HttpApi;
using Nexus.HttpApi.Registration;
using Nexus.Sample.IntegrationTests.Data;
using Nexus.Sample.IntegrationTests.Fixtures;
using Nexus.TestBase;
using Volo.Abp.Modularity;

namespace Nexus.Sample.IntegrationTests;

[DependsOn(typeof(NexusTestBaseModule), typeof(CatalogDataModule), typeof(NexusApplicationModule),
    typeof(NexusAspNetCoreModule), typeof(NexusHttpApiModule))]
public class NexusSampleIntegrationTestsModule : AbpModule
{
    public NexusSampleIntegrationTestsModule()
    {
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, CatalogAuthentication>("Test", _ => { });
        context.Services.AddMapperlyObjectMapper<NexusSampleIntegrationTestsModule>();
        context.Services.AddNexusCrudControllers<NexusSampleIntegrationTestsModule>();
    }
}
