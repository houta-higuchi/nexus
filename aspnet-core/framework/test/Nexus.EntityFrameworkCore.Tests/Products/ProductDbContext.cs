using Microsoft.EntityFrameworkCore;
using Nexus.EntityFrameworkCore.Mapping;
using Volo.Abp.EntityFrameworkCore;

namespace Nexus.EntityFrameworkCore.Tests.Products;

public class ProductDbContext : AbpDbContext<ProductDbContext>
{
    public ProductDbContext(DbContextOptions<ProductDbContext> options) : base(options)
    {
    }

    public DbSet<Product> Products
    {
        get { return Set<Product>(); }
    }

    public DbSet<ProductItem> Items
    {
        get { return Set<ProductItem>(); }
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyNexusConfigurations<ProductDbContext>();
        builder.Entity<Product>().Property(p => p.Name).HasColumnName("DisplayName");
    }
}
