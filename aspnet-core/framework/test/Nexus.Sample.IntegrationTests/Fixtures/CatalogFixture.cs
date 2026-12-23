using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Nexus.AspNetCore.Hosting;
using Nexus.EntityFrameworkCore.Migration;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Sample.IntegrationTests.Data;
using Nexus.TestBase.Fixtures;

namespace Nexus.Sample.IntegrationTests.Fixtures;

internal static class CatalogFixture
{
    public static async Task<WebApplication> StartAsync(TestEnvironment environment)
    {
        await environment.StartPostgreSqlAsync(settings =>
            ModuleFixture.RunAsync<CatalogDataModule>(services =>
                services.GetRequiredService<MigrationRunner<CatalogDbContext, CategorySeed>>().RunAsync(), settings));
        var host = await NexusApplication.CreateAsync<NexusSampleIntegrationTestsModule>(
            [], environment.Settings, web => web.UseTestServer());
        await environment.StartHostAsync(host);
        return host;
    }

    public static HttpClient Client(WebApplication host, string role)
    {
        var client = host.GetTestClient();
        client.DefaultRequestHeaders.Add("Authorization", "Test " + role);
        return client;
    }
}
