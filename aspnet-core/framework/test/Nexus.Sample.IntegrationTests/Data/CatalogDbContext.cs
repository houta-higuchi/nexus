using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Sample.IntegrationTests.Categories;
using Nexus.Sample.IntegrationTests.Products;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.Sample.IntegrationTests.Data;

public class CatalogDbContext : AbpDbContext<CatalogDbContext>
{
    public CatalogDbContext(DbContextOptions<CatalogDbContext> options) : base(options)
    {
    }

    public DbSet<Category> Categories
    {
        get { return Set<Category>(); }
    }

    public DbSet<Product> Products
    {
        get { return Set<Product>(); }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyNexusConfigurations<CatalogDbContext>();
    }
}
