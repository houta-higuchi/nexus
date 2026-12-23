using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.EntityFrameworkCore.Tests.Products;
using Xunit;

namespace Nexus.EntityFrameworkCore.Tests.Registration;

public class MappingTests
{
    public MappingTests()
    {
    }

    [Fact]
    public void Contexts_apply_only_their_business_mappings_once_before_explicit_overrides()
    {
        using var products = new ProductDbContext(new DbContextOptionsBuilder<ProductDbContext>().UseNpgsql().Options);
        using var archive = new ArchiveDbContext(new DbContextOptionsBuilder<ArchiveDbContext>().UseNpgsql().Options);

        var name = products.Model.FindEntityType(typeof(Product))!.FindProperty(nameof(Product.Name))!;
        Assert.Equal(80, name.GetMaxLength());
        Assert.Equal("DisplayName", name.GetColumnName());
        Assert.Equal("Products_Live", products.Model.FindEntityType(typeof(Product))!.GetTableName());
        Assert.Equal("Archive", archive.Model.FindEntityType(typeof(Product))!.GetTableName());
        Assert.Null(archive.Model.FindEntityType(typeof(Product))!.FindProperty(nameof(Product.Name))!.GetMaxLength());
    }

    private sealed class ArchiveDbContext : DbContext
    {
        public ArchiveDbContext(DbContextOptions<ArchiveDbContext> options) : base(options)
        {
        }

        public DbSet<Product> Products
        {
            get { return Set<Product>(); }
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            base.OnModelCreating(builder);
            builder.ApplyNexusConfigurations<ArchiveDbContext>();
        }
    }

    [NexusConfiguration<ArchiveDbContext>]
    private sealed class ArchiveConfiguration : IEntityTypeConfiguration<Product>
    {
        public ArchiveConfiguration()
        {
        }

        public void Configure(EntityTypeBuilder<Product> builder)
        {
            builder.ToTable("Archive");
        }
    }

    [NexusConfiguration<ProductDbContext>(order: 10)]
    private sealed class LiveConfiguration : IEntityTypeConfiguration<Product>
    {
        public LiveConfiguration()
        {
        }

        public void Configure(EntityTypeBuilder<Product> builder)
        {
            builder.ToTable(builder.Metadata.GetTableName() + "_Live");
            builder.Property(p => p.Name).HasMaxLength(80).HasColumnName("LiveName");
        }
    }

    [NexusConfiguration<ProductDbContext>]
    private sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
    {
        public ProductConfiguration()
        {
        }

        public void Configure(EntityTypeBuilder<Product> builder)
        {
            builder.Property(p => p.Name).HasMaxLength(40);
        }
    }
}
