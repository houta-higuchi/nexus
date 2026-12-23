using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Nexus.EntityFrameworkCore.Tests.Products;
using Nexus.Integration.TestBase.Fixtures;
using Nexus.TestBase.Fixtures;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;
using Xunit;

namespace Nexus.EntityFrameworkCore.Tests.Registration;

public class RepositoryTests
{
    public RepositoryTests()
    {
    }

    [Fact]
    public async Task Only_the_declared_aggregate_can_be_saved_and_reloaded_through_a_default_repositoryAsync()
    {
        await using var environment = new TestEnvironment();
        await environment.StartPostgreSqlAsync();
        await ModuleFixture.RunAsync<NexusEntityFrameworkCoreTestsModule>(async services =>
        {
            var products = services.GetRequiredService<IRepository<Product, Guid>>();
            Assert.Null(services.GetService<IRepository<ProductItem, Guid>>());
            Assert.Null(services.GetService<IRepository<ProductItem>>());

            var db = services.GetRequiredService<ProductDbContext>();
            await db.Database.EnsureCreatedAsync();
            var units = services.GetRequiredService<IUnitOfWorkManager>();
            var id = Guid.NewGuid();
            using (var write = units.Begin(isTransactional: true))
            {
                await products.InsertAsync(new Product(id, "Pencil"));
                await write.CompleteAsync();
            }

            using var read = units.Begin(isTransactional: false);
            Assert.Equal("Pencil", (await products.GetAsync(id)).Name);
            await read.CompleteAsync();
        }, environment.Settings);
    }
}
