using Microsoft.EntityFrameworkCore;

namespace Nexus.Iam.IntegrationTests.Products;

public sealed class ProductDatabase : DbContext
{
    public ProductDatabase(DbContextOptions<ProductDatabase> options) : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<ProjectMembership>().HasKey(m => new { m.UserId, m.ProjectId });

        var customers = model.Entity<OrderingCustomer>();
        customers.HasKey(c => c.Id);
        customers.Property(c => c.Id).HasIdentityOptions(startValue: 4);
        customers.Property(c => c.Code).HasMaxLength(64);
        customers.HasIndex(c => new { c.TenantId, c.Code }).IsUnique().AreNullsDistinct(false);
        customers.Property<uint>("Version").IsRowVersion();
        customers.Property(c => c.Name);
        customers.Property(c => c.Address);
        customers.Property(c => c.OrganizationId);
        customers.Property(c => c.OwnerId);
        customers.Property(c => c.TenantId);
        customers.HasQueryFilter(c => c.TenantId == null);

        var orders = model.Entity<ProductOrder>();
        orders.HasKey(o => o.Number);
        orders.HasOne<OrderingCustomer>().WithMany().HasForeignKey(o => o.CustomerId)
            .OnDelete(DeleteBehavior.Restrict);
        orders.Property(o => o.OrganizationId);
        orders.Property(o => o.OwnerId);
        orders.Property(o => o.TenantId);
        orders.HasQueryFilter(o => o.TenantId == null);

        var parts = model.Entity<ProductPart>();
        parts.HasKey(p => p.Id);
        parts.Property(p => p.ProductName);
        parts.Property(p => p.Label);
        parts.Property(p => p.TenantId);
        parts.HasQueryFilter(p => p.TenantId == null);

        var products = model.Entity<Product>();
        products.Property(p => p.CostAmount);
        products.Property(p => p.CustomerPhone);
        products.HasKey(p => p.Name);
        products.Property<uint>("Version").IsRowVersion();
        products.Property(p => p.OrganizationId);
        products.Property(p => p.OwnerId);
        products.Property(p => p.ProjectId);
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
