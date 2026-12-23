using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nexus.EntityFrameworkCore.Mapping;
using Nexus.Sample.IntegrationTests.Products;
using Volo.Abp.EntityFrameworkCore.Modeling;

namespace Nexus.Sample.IntegrationTests.Data;

[NexusConfiguration<CatalogDbContext>]
public sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public ProductConfiguration()
    {
    }

    public void Configure(EntityTypeBuilder<Product> builder)
    {
        builder.ConfigureByConvention();
        builder.Property(product => product.Name).HasMaxLength(80).IsRequired();
    }
}
