using Microsoft.EntityFrameworkCore;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductDatabase : DbContext
{
    public ProductDatabase(DbContextOptions<ProductDatabase> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        var products = model.Entity<Product>();
        products.HasKey(p => p.Name);
        products.Property(p => p.OrganizationId);
        products.Property(p => p.OwnerId);
        products.Property(p => p.Quantity);
        products.Property(p => p.TenantId);
        products.HasQueryFilter(p => p.TenantId == null);
    }
}
