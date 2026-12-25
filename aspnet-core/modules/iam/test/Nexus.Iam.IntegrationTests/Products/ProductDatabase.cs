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
        products.Property(p => p.CostAmount);
        products.Property(p => p.CustomerPhone);
        products.HasKey(p => p.Name);
        products.Property<uint>("Version").IsRowVersion();
        products.Property(p => p.OrganizationId);
        products.Property(p => p.OwnerId);
        products.Property(p => p.Level);
        products.Property(p => p.Quantity);
        products.Property(p => p.TenantId);
        products.HasQueryFilter(p => p.TenantId == null);
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        try
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new Volo.Abp.Data.AbpDbConcurrencyException("Product changed during the operation.", ex);
        }
    }
}
