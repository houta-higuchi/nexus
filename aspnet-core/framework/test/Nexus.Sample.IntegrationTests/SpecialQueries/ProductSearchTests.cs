using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Sample.IntegrationTests.Fixtures;
using Nexus.Sample.IntegrationTests.Products;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.Sample.IntegrationTests.SpecialQueries;

[Collection("Catalog")]
public sealed class ProductSearchTests
{
    public ProductSearchTests()
    {
    }

    [Fact]
    public async Task PostgreSql_pattern_search_coexists_with_the_default_repositoryAsync()
    {
        await using var environment = new TestEnvironment();
        var host = await CatalogFixture.StartAsync(environment);
        using var client = CatalogFixture.Client(host, "editor");
        using var response = await client.PostAsJsonAsync("/api/app/product", new { name = "Ink" });
        response.EnsureSuccessStatusCode();
        var product = await response.Content.ReadFromJsonAsync<ProductDto>();

        await using var scope = host.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        using var unit = services.GetRequiredService<IUnitOfWorkManager>().Begin(isTransactional: false);
        var standard = services.GetRequiredService<IRepository<Product, Guid>>();
        var specialized = services.GetRequiredService<IProductSearchRepository>();
        Assert.IsNotAssignableFrom<IProductSearchRepository>(standard);
        Assert.Equal("Ink", (await standard.GetAsync(product!.Id)).Name);
        Assert.Equal(product.Id, await specialized.FindFirstIdAsync("i_K"));
        Assert.Null(await specialized.FindFirstIdAsync("p%"));
        await unit.CompleteAsync();
    }
}
