using Nexus.Sample.IntegrationTests.Categories;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Domain.Repositories;

namespace Nexus.Sample.IntegrationTests.Fixtures;

public class CategorySeed : IDataSeedContributor, ITransientDependency
{
    private readonly IRepository<Category, Guid> _categories;

    public CategorySeed(IRepository<Category, Guid> categories)
    {
        _categories = categories;
    }

    public async Task SeedAsync(DataSeedContext context)
    {
        if (await _categories.GetCountAsync() == 0)
            await _categories.InsertAsync(new Category(Guid.NewGuid(), "Office"));
    }
}
