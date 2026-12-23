using System.Net;
using System.Net.Http.Json;
using Nexus.Application.Contracts.Pagination;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.Sample.IntegrationTests.Fixtures;
using Xunit;

namespace Nexus.Sample.IntegrationTests.Categories;

[Collection("Catalog")]
public sealed class CategoryTests
{
    public CategoryTests()
    {
    }

    [Fact]
    public async Task Migrated_catalog_exposes_only_list_and_detail_for_categoriesAsync()
    {
        await using var environment = new TestEnvironment();
        var host = await CatalogFixture.StartAsync(environment);
        using var client = CatalogFixture.Client(host, "editor");
        const string path = "/api/app/category";
        var page = await client.GetFromJsonAsync<PageResultDto<CategoryDto>>(path);
        var category = Assert.Single(page!.Items);
        Assert.Equal("Office", category.Name);
        var detail = $"{path}/{category.Id}";
        Assert.Equal("Office", (await client.GetFromJsonAsync<CategoryDto>(detail))!.Name);
        using var create = await client.PostAsJsonAsync(path, new { name = "Other" });
        using var update = await client.PutAsJsonAsync(detail, new { name = "Other" });
        using var delete = await client.DeleteAsync(detail);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, create.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, update.StatusCode);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, delete.StatusCode);
    }
}
